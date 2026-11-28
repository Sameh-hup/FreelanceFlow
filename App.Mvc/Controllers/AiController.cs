using App.BLL.Interfaces.Services;
using App.DAL.Entities;
using App.DAL.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

namespace App.Mvc.Controllers;

[Authorize(Roles = "Freelancer")]
public class AiController : Controller
{
    private readonly IChatClient _chatClient;
    private readonly UserManager<User> _userManager;
    private readonly IProjectService _projectService;
    private readonly ITaskService _taskService;
    private readonly IInvoiceService _invoiceService;

    public AiController(
        IChatClient chatClient,
        UserManager<User> userManager,
        IProjectService projectService,
        ITaskService taskService,
        IInvoiceService invoiceService)
    {
        _chatClient = chatClient;
        _userManager = userManager;
        _projectService = projectService;
        _taskService = taskService;
        _invoiceService = invoiceService;
    }

    [HttpGet]
    public IActionResult Chat()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Chat([FromBody] ChatMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Message))
            return BadRequest(new { error = "Empty message" });

        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var tools = GetTools(user.Id);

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
                "You respond in a professional, clear, and concise manner, and use the available tools whenever needed to fulfill the user's requests or answer their questions."),
            new(ChatRole.User, request.Message)
        };

        var response = await _chatClient.GetResponseAsync(messages, chatOptions);
        return Json(new { reply = response.Text });
    }

    // ============================================================
    // Tools: Level 1 (Read/Inquiry) + Level 2 (Safe Assisted Actions)
    // ============================================================
    private List<AITool> GetTools(string freelancerId)
    {
        return
        [
            // ------------------------------------------------------------
            // Level 1: Read / Query Tools
            // ------------------------------------------------------------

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
                    return $"Error adding task: {ex.Message}";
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
                    return $"Error updating task status: {ex.Message}";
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
                    return $"Error adding milestone: {ex.Message}";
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
}
