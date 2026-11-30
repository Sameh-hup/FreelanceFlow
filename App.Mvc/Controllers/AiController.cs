using App.BLL.Interfaces.Services;
using App.BLL.Services.Clock;
using App.DAL.Data;
using App.DAL.Entities;
using App.DAL.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using System.Globalization;

namespace App.Mvc.Controllers;

[Authorize(Roles = "Freelancer")]
public class AiController : Controller
{
    private readonly IChatClient _chatClient;
    private readonly UserManager<User> _userManager;
    private readonly IProjectService _projectService;
    private readonly ITaskService _taskService;
    private readonly IInvoiceService _invoiceService;
    private readonly AppDbContext _context;
    private readonly IClock _clock;

    public AiController(
        IChatClient chatClient,
        UserManager<User> userManager,
        IProjectService projectService,
        ITaskService taskService,
        IInvoiceService invoiceService,
        AppDbContext context,
        IClock clock)
    {
        _chatClient = chatClient;
        _userManager = userManager;
        _projectService = projectService;
        _taskService = taskService;
        _invoiceService = invoiceService;
        _context = context;
        _clock = clock;
    }

    [HttpGet]
    public IActionResult Chat()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai-chat")]
    public async Task<IActionResult> Chat([FromBody] ChatMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Message))
            return BadRequest(new { error = "Empty message" });

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var planHolder = new PlanHolder();
        var tools = GetTools(user.Id, planHolder);

        var chatOptions = new ChatOptions
        {
            Temperature = 0.2f,
            MaxOutputTokens = 2048,
            Tools = tools
        };

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System,
                "You are a smart personal AI assistant for freelancers inside the FreelanceFlow platform. " +
                "You help the user track and manage their projects, milestones, tasks, and invoices. " +
                "You respond in a professional, clear, and concise manner, and use the available tools whenever needed to fulfill the user's requests or answer their questions. " +
                "When the user asks you to suggest or plan milestones and tasks for a project, call get_my_projects if you need the project id, then call propose_project_plan ONCE with a realistic plan. " +
                "propose_project_plan does NOT save anything: the user sees a confirmation card and must press Confirm. Never say that a plan was saved or applied yourself. " +
                "Never delete anything. Reply in the same language the user writes in."),
        };

        // Conversation memory: the browser sends the last few turns with each request.
        if (request.History != null)
        {
            foreach (var h in request.History.TakeLast(10))
            {
                if (string.IsNullOrWhiteSpace(h?.Text)) continue;
                var role = string.Equals(h.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant
                         : string.Equals(h.Role, "user", StringComparison.OrdinalIgnoreCase) ? ChatRole.User
                         : (ChatRole?)null;
                if (role == null) continue;
                var text = h.Text.Length > 2000 ? h.Text.Substring(0, 2000) : h.Text;
                messages.Add(new ChatMessage(role.Value, text));
            }
        }

        messages.Add(new ChatMessage(ChatRole.User, request.Message));

        try
        {
            var response = await _chatClient.GetResponseAsync(messages, chatOptions);
            var reply = string.IsNullOrWhiteSpace(response.Text)
                ? (planHolder.Plan != null ? "I prepared a plan for you. Please review it and press Confirm to save it." : "I couldn't come up with an answer. Please try rephrasing.")
                : response.Text;
            return Json(new { reply, plan = planHolder.Plan });
        }
        catch (Exception)
        {
            // Groq down, bad/missing API key, rate limit, network... return a friendly message instead of a 500.
            return Json(new
            {
                failed = true,
                reply = "Sorry, the AI service isn't available right now. Please try again in a moment."
            });
        }
    }

    // ============================================================
    // AI project plan: validation + confirmation endpoint
    // ============================================================
    private const int MaxPlanMilestones = 8;
    private const int MaxPlanTasksPerMilestone = 10;
    private const int MaxPlanTasksTotal = 40;

    // Builds a validated plan (with real dates) from the model's offsets. Returns null and an error message on failure.
    private PlanDto? BuildPlan(Project project, List<PlanMilestoneInput>? input, out string error)
    {
        error = string.Empty;
        if (input == null || input.Count == 0) { error = "The plan has no milestones."; return null; }
        if (input.Count > MaxPlanMilestones) { error = $"Too many milestones (max {MaxPlanMilestones})."; return null; }

        var today = _clock.CairoToday;
        var from = today > project.StartDate && today <= project.Deadline ? today : project.StartDate;
        var totalTasks = 0;
        var plan = new PlanDto { ProjectId = project.ID, ProjectName = project.Name };

        foreach (var m in input)
        {
            var name = m?.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name)) { error = "A milestone name is empty."; return null; }
            if (name.Length > 150) { error = "A milestone name is longer than 150 characters."; return null; }

            var tasks = m!.Tasks ?? new List<PlanTaskInput>();
            if (tasks.Count > MaxPlanTasksPerMilestone) { error = $"Too many tasks in one milestone (max {MaxPlanTasksPerMilestone})."; return null; }

            var mDue = ClampDate(from.AddDays(Math.Clamp(m.DueOffsetDays, 0, 3650)), from, project.Deadline);
            var milestone = new PlanMilestoneDto { Name = name, DueDate = mDue.ToString("yyyy-MM-dd") };

            foreach (var t in tasks)
            {
                var title = t?.Title?.Trim();
                if (string.IsNullOrWhiteSpace(title)) { error = "A task title is empty."; return null; }
                if (title.Length > 200) { error = "A task title is longer than 200 characters."; return null; }
                if (!TryParsePriority(t!.Priority, out var priority)) { error = $"Invalid priority '{t.Priority}'. Use Low, Medium or High."; return null; }

                var tDue = ClampDate(from.AddDays(Math.Clamp(t.DueOffsetDays, 0, 3650)), from, mDue);
                milestone.Tasks.Add(new PlanTaskDto { Title = title, Priority = priority.ToString(), DueDate = tDue.ToString("yyyy-MM-dd") });
                totalTasks++;
            }

            plan.Milestones.Add(milestone);
        }

        if (totalTasks > MaxPlanTasksTotal) { error = $"Too many tasks in total (max {MaxPlanTasksTotal})."; return null; }
        return plan;
    }

    private static DateOnly ClampDate(DateOnly value, DateOnly min, DateOnly max)
        => value < min ? min : (value > max ? max : value);

    private static bool TryParsePriority(string? text, out TaskPriority priority)
    {
        priority = TaskPriority.Medium;
        if (string.IsNullOrWhiteSpace(text)) return false;
        return Enum.TryParse(text.Trim(), true, out priority) && Enum.IsDefined(typeof(TaskPriority), priority);
    }

    // Saves a confirmed plan: every value is validated again, then all milestones and tasks are inserted in ONE transaction.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyPlan([FromBody] PlanDto request)
    {
        const string friendly = "I couldn't save the plan. Nothing was changed. Please try again.";
        try
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();
            if (request == null || request.Milestones == null || request.Milestones.Count == 0)
                return Json(new { ok = false, error = "The plan is empty." });

            var project = await _context.Projects
                .Include(p => p.Client)
                .FirstOrDefaultAsync(p => p.ID == request.ProjectId && p.Client.UserID == user.Id && !p.Client.IsDeleted);
            if (project == null)
                return Json(new { ok = false, error = "Project not found or you do not have access to it." });

            if (request.Milestones.Count > MaxPlanMilestones)
                return Json(new { ok = false, error = $"Too many milestones (max {MaxPlanMilestones})." });

            var newMilestones = new List<Milestone>();
            var totalTasks = 0;

            foreach (var m in request.Milestones)
            {
                var name = m?.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
                    return Json(new { ok = false, error = "A milestone name is empty or too long." });
                if (!DateOnly.TryParseExact(m!.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var mDue))
                    return Json(new { ok = false, error = $"Invalid due date for milestone '{name}'." });
                if (mDue < project.StartDate || mDue > project.Deadline)
                    return Json(new { ok = false, error = $"Milestone '{name}' must be between the project start ({project.StartDate:yyyy-MM-dd}) and deadline ({project.Deadline:yyyy-MM-dd})." });

                var tasks = m.Tasks ?? new List<PlanTaskDto>();
                if (tasks.Count > MaxPlanTasksPerMilestone)
                    return Json(new { ok = false, error = $"Too many tasks in milestone '{name}'." });

                var milestone = new Milestone { ProjectID = project.ID, Name = name, DueDate = mDue };
                var order = 1;
                foreach (var t in tasks)
                {
                    var title = t?.Title?.Trim();
                    if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
                        return Json(new { ok = false, error = $"A task title in '{name}' is empty or too long." });
                    if (!TryParsePriority(t!.Priority, out var priority))
                        return Json(new { ok = false, error = $"Invalid priority in task '{title}'." });
                    if (!DateOnly.TryParseExact(t.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tDue))
                        return Json(new { ok = false, error = $"Invalid due date for task '{title}'." });
                    if (tDue > mDue || tDue < project.StartDate)
                        return Json(new { ok = false, error = $"Task '{title}' must be due between the project start and its milestone date." });

                    milestone.Tasks.Add(new TaskItem
                    {
                        Title = title,
                        Priority = priority,
                        DueDate = tDue,
                        Status = TaskItemStatus.Pending,
                        SortOrder = order++
                    });
                    totalTasks++;
                }

                newMilestones.Add(milestone);
            }

            if (totalTasks > MaxPlanTasksTotal)
                return Json(new { ok = false, error = $"Too many tasks in total (max {MaxPlanTasksTotal})." });

            await using var tx = await _context.Database.BeginTransactionAsync();
            var sort = await _context.Milestones.Where(x => x.ProjectID == project.ID).MaxAsync(x => (int?)x.SortOrder) ?? 0;
            foreach (var nm in newMilestones)
            {
                nm.SortOrder = ++sort;
                _context.Milestones.Add(nm);
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return Json(new
            {
                ok = true,
                milestones = newMilestones.Count,
                tasks = totalTasks,
                message = $"The plan was applied to project '{project.Name}': {newMilestones.Count} milestones and {totalTasks} tasks were added."
            });
        }
        catch (Exception)
        {
            return Json(new { ok = false, error = friendly });
        }
    }

    // ============================================================
    // Tools: Level 1 (Read/Inquiry) + Level 2 (Safe Assisted Actions)
    // ============================================================
    private List<AITool> GetTools(string freelancerId, PlanHolder planHolder)
    {
        return
        [
            // ------------------------------------------------------------
            // Level 1: Read / Query Tools
            // ------------------------------------------------------------

            // 0. Suggest a plan (NOT saved: the user must confirm it in the chat card)
            AIFunctionFactory.Create(async (int projectId, List<PlanMilestoneInput> milestones) =>
            {
                try
                {
                    var project = await _context.Projects
                        .Include(p => p.Client)
                        .FirstOrDefaultAsync(p => p.ID == projectId && p.Client.UserID == freelancerId && !p.Client.IsDeleted);
                    if (project == null)
                        return "Error: project not found or it does not belong to the current user.";

                    var plan = BuildPlan(project, milestones, out var error);
                    if (plan == null)
                        return "Error: " + error + " Fix the plan and call propose_project_plan again.";

                    planHolder.Plan = plan;
                    return "The plan was NOT saved. It is now shown to the user as a confirmation card with Confirm and Cancel buttons. " +
                           "Briefly summarize it in one or two sentences and ask the user to press Confirm. Do not say it was saved.";
                }
                catch (Exception)
                {
                    return "Error: could not prepare the plan.";
                }
            }, new()
            {
                Name = "propose_project_plan",
                Description = "Proposes milestones with tasks for one project. Nothing is saved until the user confirms. " +
                              "Parameters: projectId (integer), milestones (1-8 items). Each milestone has name, dueOffsetDays (days after the plan start, 0-365) and tasks (0-10 items). " +
                              "Each task has title, priority (Low, Medium or High) and dueOffsetDays (days after the plan start, not later than its milestone)."
            }),

            // 1. المهام المتأخرة
            AIFunctionFactory.Create(async () =>
            {
                var overdueTasks = await _taskService.GetOverdueTasksAsync(freelancerId);
                return overdueTasks.Select(t => new
                {
                    t.ID,
                    t.Title,
                    Priority = t.Priority.ToString(),
                    DueDate = t.DueDate.ToString("yyyy-MM-dd"),
                    MilestoneName = t.Milestone?.Name,
                    ProjectName = t.Milestone?.Project?.Name
                });
            }, new()
            {
                Name = "get_overdue_tasks",
                Description = "Retrieves all overdue tasks past their due date for the current freelancer."
            }),

            // 2. ملخص كل المشاريع
            AIFunctionFactory.Create(async () =>
            {
                var projects = await _projectService.GetProjectsAsync(freelancerId);
                return projects.Select(p => new
                {
                    p.ID,
                    p.Name,
                    Status = p.Status.ToString(),
                    Budget = p.Budget,
                    Currency = p.Currency.ToString(),
                    Deadline = p.Deadline.ToString("yyyy-MM-dd"),
                    ClientName = p.Client?.CompanyName
                });
            }, new()
            {
                Name = "get_my_projects",
                Description = "Retrieves a summary of all projects for the current freelancer with ID, name, status, budget, and deadline."
            }),

            // 3. تفاصيل مشروع محدد (بما فيها المراحل والمهام)
            AIFunctionFactory.Create(async (int projectId) =>
            {
                var project = await _projectService.GetProjectDetailsAsync(projectId, freelancerId);
                if (project == null)
                    return (object)new { error = $"Project with ID {projectId} was not found or access is denied." };

                return (object)new
                {
                    project.ID,
                    project.Name,
                    project.Description,
                    Status = project.Status.ToString(),
                    Budget = project.Budget,
                    StartDate = project.StartDate.ToString("yyyy-MM-dd"),
                    Deadline = project.Deadline.ToString("yyyy-MM-dd"),
                    ClientName = project.Client?.CompanyName,
                    Milestones = project.Milestones.Select(m => new
                    {
                        m.ID,
                        m.Name,
                        DueDate = m.DueDate.ToString("yyyy-MM-dd"),
                        Tasks = m.Tasks.Select(t => new
                        {
                            t.ID,
                            t.Title,
                            Status = t.Status.ToString(),
                            Priority = t.Priority.ToString(),
                            DueDate = t.DueDate.ToString("yyyy-MM-dd")
                        })
                    })
                };
            }, new()
            {
                Name = "get_project_details",
                Description = "Retrieves full details of a specific project by ID, including its milestones and their tasks."
            }),

            // 4. ملخص الفواتير
            AIFunctionFactory.Create(async () =>
            {
                var invoices = await _invoiceService.GetInvoicesAsync(freelancerId);
                return invoices.Select(i => new
                {
                    i.ID,
                    ProjectName = i.Project?.Name,
                    ClientName = i.Project?.Client?.CompanyName,
                    Amount = i.Amount,
                    RemainingBalance = _invoiceService.CalculateRemainingBalance(i),
                    Status = _invoiceService.CalculateInvoiceStatus(i).ToString(),
                    DueDate = i.DueDate.ToString("yyyy-MM-dd")
                });
            }, new()
            {
                Name = "get_invoices_summary",
                Description = "Retrieves a summary of all invoices for the current freelancer including amounts, remaining balances, status, and due dates."
            }),

            // ------------------------------------------------------------
            // Level 2: Safe Assisted Actions
            // ------------------------------------------------------------

            // 5. إضافة مهمة جديدة تحت مرحلة معينة
            AIFunctionFactory.Create(async (int milestoneId, string title, string? priority, string? dueDate) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(title))
                        return "Task title cannot be empty.";

                    var taskPriority = TaskPriority.Medium;
                    if (!string.IsNullOrWhiteSpace(priority) && Enum.TryParse<TaskPriority>(priority, true, out var parsedPriority))
                    {
                        taskPriority = parsedPriority;
                    }

                    DateOnly taskDueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
                    if (!string.IsNullOrWhiteSpace(dueDate) && DateOnly.TryParse(dueDate, out var parsedDate))
                    {
                        taskDueDate = parsedDate;
                    }

                    var task = new TaskItem
                    {
                        MilestoneID = milestoneId,
                        Title = title.Trim(),
                        Priority = taskPriority,
                        DueDate = taskDueDate,
                        Status = TaskItemStatus.Pending
                    };

                    var success = await _taskService.AddTaskAsync(task, freelancerId);
                    return success
                        ? $"Task '{title}' was added successfully to milestone #{milestoneId} with due date {taskDueDate:yyyy-MM-dd}."
                        : "Failed to add task.";
                }
                catch (Exception ex)
                {
                    return $"Error adding task: {this.SafeMessage(ex)}";
                }
            }, new()
            {
                Name = "add_task",
                Description = "Creates a new task under a specific milestone. Parameters: milestoneId (integer), title (string), priority ('Low', 'Medium', 'High'), dueDate ('yyyy-MM-dd')."
            }),

            // 6. تحديث حالة مهمة
            AIFunctionFactory.Create(async (int taskId, string newStatus) =>
            {
                try
                {
                    if (!Enum.TryParse<TaskItemStatus>(newStatus, true, out var status))
                        return $"Invalid status '{newStatus}'. Allowed values are: Pending, InProgress, Completed.";

                    var success = await _taskService.UpdateTaskStatusAsync(taskId, status, freelancerId);
                    return success
                        ? $"Task #{taskId} status has been updated to {status} successfully."
                        : $"Task #{taskId} not found or you do not have permission to update it.";
                }
                catch (Exception ex)
                {
                    return $"Error updating task status: {this.SafeMessage(ex)}";
                }
            }, new()
            {
                Name = "update_task_status",
                Description = "Updates the status of a specific task. Parameters: taskId (integer), newStatus ('Pending', 'InProgress', 'Completed')."
            }),

            // 7. إضافة مرحلة جديدة لمشروع
            AIFunctionFactory.Create(async (int projectId, string name, string dueDate) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(name))
                        return "Milestone name cannot be empty.";

                    if (!DateOnly.TryParse(dueDate, out var parsedDueDate))
                        return "Invalid due date format. Please use 'yyyy-MM-dd'.";

                    var milestone = new Milestone
                    {
                        ProjectID = projectId,
                        Name = name.Trim(),
                        DueDate = parsedDueDate
                    };

                    var success = await _taskService.AddMilestoneAsync(milestone, freelancerId);
                    return success
                        ? $"Milestone '{name}' added successfully to project #{projectId} with due date {parsedDueDate:yyyy-MM-dd}."
                        : "Failed to add milestone.";
                }
                catch (Exception ex)
                {
                    return $"Error adding milestone: {this.SafeMessage(ex)}";
                }
            }, new()
            {
                Name = "add_milestone",
                Description = "Creates a new milestone under a specific project. Parameters: projectId (integer), name (string), dueDate ('yyyy-MM-dd')."
            })
        ];
    }
}

public class ChatMessageRequest
{
    public string Message { get; set; } = string.Empty;
    public List<ChatHistoryItem>? History { get; set; }
}

public class ChatHistoryItem
{
    public string Role { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

// ---- AI project plan models ----

public class PlanHolder
{
    public PlanDto? Plan { get; set; }
}

// What the AI sends (offsets in days, no dates)
public class PlanMilestoneInput
{
    public string Name { get; set; } = string.Empty;
    public int DueOffsetDays { get; set; }
    public List<PlanTaskInput> Tasks { get; set; } = new();
}

public class PlanTaskInput
{
    public string Title { get; set; } = string.Empty;
    public string Priority { get; set; } = "Medium";
    public int DueOffsetDays { get; set; }
}

// What the confirmation card shows and what the browser sends back on Confirm (real dates)
public class PlanDto
{
    public int ProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public List<PlanMilestoneDto> Milestones { get; set; } = new();
}

public class PlanMilestoneDto
{
    public string Name { get; set; } = string.Empty;
    public string DueDate { get; set; } = string.Empty;
    public List<PlanTaskDto> Tasks { get; set; } = new();
}

public class PlanTaskDto
{
    public string Title { get; set; } = string.Empty;
    public string Priority { get; set; } = "Medium";
    public string DueDate { get; set; } = string.Empty;
}
