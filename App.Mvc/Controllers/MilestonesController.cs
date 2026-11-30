using App.BLL.Interfaces.Services;
using App.DAL.Entities;
using App.Mvc.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace App.Mvc.Controllers;

[Authorize(Roles = "Freelancer")]
public class MilestonesController : Controller
{
    private readonly ITaskService _taskService;
    private readonly UserManager<User> _userManager;

    public MilestonesController(
        ITaskService taskService,
        UserManager<User> userManager)
    {
        _taskService = taskService;
        _userManager = userManager;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(AddMilestoneViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        try
        {
            var milestone = new Milestone
            {
                ProjectID = model.ProjectID,
                Name = model.Name,
                DueDate = model.DueDate,
                SortOrder = model.SortOrder
            };

            var success = await _taskService.AddMilestoneAsync(milestone, user.Id);
            if (success)
            {
                TempData["SuccessMessage"] = $"Milestone '{model.Name}' added successfully.";
            }
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = this.SafeMessage(ex);
        }

        return RedirectToAction("Details", "Projects", new { id = model.ProjectID });
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult>Edit(int id , int projectId , string name ,DateOnly dueDate)
    {
        var user = await _userManager.GetUserAsync (User);
        if(user == null) return Challenge();

        try
        {
            var milestone = new Milestone
            {
                ID = id,
                Name = name,
                DueDate = dueDate,
            };
            var success = await _taskService.UpdateMilestoneAsync(milestone, user.Id);
            if (success)

                TempData["SuccessMessage"] = "Milestone updated successfully.";
            else
                TempData["ErrorMessage"] = "Milestone not found or you do not have access to it.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = this.SafeMessage(ex);
        }
        return RedirectToAction("Details", "Projects", new { id = projectId });
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int milestoneId, int projectId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        var success = await _taskService.DeleteMilestoneAsync(milestoneId, user.Id);
        if (success)
            TempData["SuccessMessage"] = "Milestone deleted successfully.";
        else
            TempData["ErrorMessage"] = "Milestone not found or you do not have access to it.";
        return RedirectToAction("Details", "Projects", new { id = projectId });
    }
}
