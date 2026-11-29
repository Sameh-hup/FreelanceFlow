using App.BLL.Interfaces.Services;
using App.BLL.Services;
using App.DAL.Entities;
using App.Mvc.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace App.Mvc.Controllers;

[Authorize(Roles = "Freelancer")]
public class ClientsController : Controller
{
    private readonly IClientService _clientService;
    private readonly IAuthService _authService;
    private readonly UserManager<User> _userManager;
    private readonly IEmailService _emailService;

    public ClientsController(
        IClientService clientService,
        IAuthService authService,
        UserManager<User> userManager,
        IEmailService emailService)
    {
        _clientService = clientService;
        _authService = authService;
        _userManager = userManager;
        _emailService = emailService;
    }

    private async Task<string?> GetFreelancerIdAsync()
    {
        var user = await _userManager.GetUserAsync(User);
        return user?.Id;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        var clients = await _clientService.GetClientsAsync(freelancerId, search);
        var models = clients.Select(ClientViewModel.FromEntity).ToList();

        ViewBag.Search = search;
        return View(models);
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new ClientViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ClientViewModel model)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        if (!ModelState.IsValid)
            return View(model);

        var success = await _clientService.CreateClientAsync(model.ToEntity(freelancerId), freelancerId);
        if (success)
        {
            TempData["SuccessMessage"] = $"Client '{model.CompanyName}' created successfully.";
            return RedirectToAction(nameof(Index));
        }

        ModelState.AddModelError(string.Empty, "Unable to save client. Please check your inputs.");
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        var client = await _clientService.GetClientByIdAsync(id, freelancerId);
        if (client == null)
            return NotFound();

        return View(ClientViewModel.FromEntity(client));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ClientViewModel model)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        if (!ModelState.IsValid)
            return View(model);

        model.ID = id;
        var success = await _clientService.UpdateClientAsync(model.ToEntity(freelancerId), freelancerId);
        if (success)
        {
            TempData["SuccessMessage"] = $"Client '{model.CompanyName}' updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        ModelState.AddModelError(string.Empty, "Failed to update client.");
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        var client = await _clientService.GetClientByIdAsync(id, freelancerId);
        if (client == null)
            return NotFound();
      

        return View(client);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        var success = await _clientService.SoftDeleteClientAsync(id, freelancerId);
        if (success)
        {
            TempData["SuccessMessage"] = "Client moved to trash.";
        }
        else
        {
            TempData["ErrorMessage"] = "Could not delete client.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(int clientId, string clientEmail)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        try
        {
            var inviteLink = await _authService.GenerateClientInvitationLinkAsync(clientId, clientEmail, freelancerId);
            //var activationUrl = Url.Action("ClientInvite", "Account", new { token = inviteLink }, Request.Scheme);
            var activationUrl = inviteLink.StartsWith("http")
            ? inviteLink
            : $"{Request.Scheme}://{Request.Host}{inviteLink}";
            //TempData["SuccessMessage"] = $"Invitation generated! Activation link: {activationUrl}";
            //TempData["InviteLink"] = activationUrl;
            var client = await _clientService.GetClientByIdAsync(clientId, freelancerId);
            if (client == null) return Challenge();
            var clientName = client.CompanyName ?? "valued Client";

            //message body html 
            var emailBody = $@"
        <div style='font-family: Arial, sans-serif; max-width: 600px; margin: auto; padding: 20px; border: 1px solid #e2e8f0; border-radius: 8px;'>
            <h2 style='color: #4f46e5;'>Welcome to FreelanceFlow!</h2>
            <p>Hello <strong>{clientName}</strong>,</p>
            <p>You have been invited to join the FreelanceFlow Client Portal. You can track your projects, view milestones, and manage invoices easily.</p>
            <div style='text-align: center; margin: 30px 0;'>
                <a href='{activationUrl}' style='background-color: #4f46e5; color: white; padding: 12px 24px; text-decoration: none; border-radius: 6px; font-weight: bold; display: inline-block;'>
                    Activate Your Account
                </a>
            </div>
            <p style='color: #64748b; font-size: 13px;'>If the button doesn't work, copy and paste this link in your browser:<br/><a href='{activationUrl}'>{activationUrl}</a></p>
        </div>";

            await _emailService.SendEmailAsync(clientEmail, "Invitation to FreelanceFlow Client Portal", emailBody);
            TempData["SuccessMessage"] = $"Invitation email sent successfully to {clientEmail}!";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = $"Failed to send invitation: {ex.Message}";
        }

        return RedirectToAction(nameof(Index));
    }
}
