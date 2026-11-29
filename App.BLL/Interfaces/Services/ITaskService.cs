using App.DAL.Entities;
using App.DAL.Enums;

namespace App.BLL.Interfaces.Services;

public interface ITaskService
{
    Task<bool> AddMilestoneAsync(Milestone milestone, string freelancerId);
    Task<bool> AddTaskAsync(TaskItem task, string freelancerId);
    Task<bool> UpdateTaskAsync(TaskItem updatedTask, string freelancerId);
    Task<bool> DeleteTaskAsync(int taskId, string freelancerId);
    Task<bool> UpdateTaskStatusAsync(int taskId, TaskItemStatus newStatus, string freelancerId);
    Task<List<TaskItem>> GetOverdueTasksAsync(string freelancerId);
    MilestoneStatus CalculateMilestoneStatus(Milestone milestone);
    bool IsTaskOverdue(TaskItem task);

    Task<bool> UpdateMilestoneAsync(Milestone updatedMilestone, string freelancerId);
    Task<bool> DeleteMilestoneAsync(int milestoneId, string freelancerId);

}
