using App.BLL.Interfaces;
using App.BLL.Interfaces.Services;
using App.BLL.Services.Clock;
using App.DAL.Data;
using App.DAL.Entities;
using App.DAL.Enums;
using Microsoft.EntityFrameworkCore;

namespace App.BLL.Services;

public class TaskService : ITaskService
{
    private readonly IRepository<Milestone> _milestoneRepository;
    private readonly IRepository<TaskItem> _taskRepository;
    private readonly IProjectRepository _projectRepository;
    private readonly IClock _clock;
    private readonly AppDbContext _context;

    public TaskService(
        IRepository<Milestone> milestoneRepository,
        IRepository<TaskItem> taskRepository,
        IProjectRepository projectRepository,
        IClock clock,
        AppDbContext context)
    {
        _milestoneRepository = milestoneRepository;
        _taskRepository = taskRepository;
        _projectRepository = projectRepository;
        _clock = clock;
        _context = context;
    }

    public async Task<bool> AddMilestoneAsync(Milestone milestone, string freelancerId)
    {
        var project = await _context.Projects
            .Include(p => p.Client)
            .FirstOrDefaultAsync(p => p.ID == milestone.ProjectID && p.Client.UserID == freelancerId && !p.Client.IsDeleted);

        if (project == null)
            throw new UnauthorizedAccessException("Project not found or you do not have permission to access it.");

        if (milestone.DueDate < project.StartDate || milestone.DueDate > project.Deadline)
        {
            throw new ArgumentOutOfRangeException(
                nameof(milestone.DueDate),
                $"Milestone Due Date ({milestone.DueDate}) must be between Project Start Date ({project.StartDate}) and Deadline ({project.Deadline}) inclusive .");
        }

        await _milestoneRepository.AddAsync(milestone);
        return await _milestoneRepository.SaveChangesAsync() > 0;
    }

    public async Task<bool> AddTaskAsync(TaskItem task, string freelancerId)
    {
        var milestone = await _context.Milestones
            .Include(m => m.Project)
                .ThenInclude(p => p.Client)
            .FirstOrDefaultAsync(m => m.ID == task.MilestoneID && m.Project.Client.UserID == freelancerId && !m.Project.Client.IsDeleted);

        if (milestone == null)
            throw new UnauthorizedAccessException("Milestone not found or you do not have permission to access it.");

        if (task.DueDate > milestone.DueDate)
        {
            throw new ArgumentOutOfRangeException(
                nameof(task.DueDate),
                $"Task Due Date ({task.DueDate}) cannot exceed Milestone Due Date ({milestone.DueDate}) .");
        }

        task.Status = TaskItemStatus.Pending;

        await _taskRepository.AddAsync(task);
        return await _taskRepository.SaveChangesAsync() > 0;
    }

    public async Task<bool> UpdateTaskStatusAsync(int taskId, TaskItemStatus newStatus, string freelancerId)
    {
        var task = await _context.Tasks
            .Include(t => t.Milestone)
                .ThenInclude(m => m.Project)
                    .ThenInclude(p => p.Client)
            .FirstOrDefaultAsync(t => t.ID == taskId && t.Milestone.Project.Client.UserID == freelancerId && !t.Milestone.Project.Client.IsDeleted);

        if (task == null)
            return false;

        task.Status = newStatus;

        _taskRepository.Update(task);
        return await _taskRepository.SaveChangesAsync() > 0;
    }

    public async Task<List<TaskItem>> GetOverdueTasksAsync(string freelancerId)
    {
        var today = _clock.CairoToday;

        return await _context.Tasks
            .Include(t => t.Milestone)
                .ThenInclude(m => m.Project)
                    .ThenInclude(p => p.Client)
            .Where(t => t.Milestone.Project.Client.UserID == freelancerId &&
                        !t.Milestone.Project.Client.IsDeleted &&
                        (t.Milestone.Project.Status == ProjectStatus.NotStarted ||
                         t.Milestone.Project.Status == ProjectStatus.InProgress ||
                         t.Milestone.Project.Status == ProjectStatus.OnHold) &&
                        t.Status != TaskItemStatus.Completed &&
                        t.DueDate < today)
            .ToListAsync();
    }

    public MilestoneStatus CalculateMilestoneStatus(Milestone milestone)
    {
        var tasks = milestone.Tasks?.ToList() ?? new List<TaskItem>();

        if (tasks.Count == 0 || tasks.All(t => t.Status == TaskItemStatus.Pending))
        {
            return MilestoneStatus.Pending;
        }

        if (tasks.All(t => t.Status == TaskItemStatus.Completed))
        {
            return MilestoneStatus.Completed;
        }

        return MilestoneStatus.InProgress;
    }

    public bool IsTaskOverdue(TaskItem task)
    {
        return task.Status != TaskItemStatus.Completed && task.DueDate < _clock.CairoToday;
    }

    public async Task<bool> UpdateTaskAsync(TaskItem updatedTask)
    {
        var task = await _taskRepository.GetByIdAsync(updatedTask.ID);
        if(task == null) return false;

        task.Title = updatedTask.Title;
        task.Priority = updatedTask.Priority;
        task.DueDate = updatedTask.DueDate;
        
        _taskRepository.Update(task);
        return await _taskRepository.SaveChangesAsync() > 0;

    }

    public async Task<bool> DeleteTaskAsync(int TaskId )
    {
        var task = await _taskRepository.GetByIdAsync(TaskId);
        if (task == null)return false;
        _taskRepository.Delete(task);
        return await _taskRepository.SaveChangesAsync() > 0;
    }

    public async Task<bool> UpdateMilestoneAsync(Milestone updatedMilestone)
    {
        var milestone = await _milestoneRepository.GetByIdAsync(updatedMilestone.ID);
        if (milestone == null) return false;
        milestone.Name = updatedMilestone.Name;
        milestone.DueDate = updatedMilestone.DueDate;
        _milestoneRepository.Update(milestone);
        return await _milestoneRepository.SaveChangesAsync() > 0;
    }

    public async Task<bool> DeleteMilestoneAsync(int milestoneId)
    {
        var milestone = await _milestoneRepository.GetByIdAsync(milestoneId);
        if (milestone == null) return false;
        _milestoneRepository.Delete(milestone);
        return await _milestoneRepository.SaveChangesAsync() > 0;
    }

}
