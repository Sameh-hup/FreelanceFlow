using App.BLL.Interfaces.Services;
using App.BLL.Services;
using App.DAL.Entities;
using App.Mvc.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Net;

namespace App.Mvc.Controllers;

[Authorize(Roles = "Freelancer")]
public class ClientsController : Controller
{
    private readonly IClientService _clientService;
    private readonly IAuthService _authService;
    private readonly UserManager<User> _userManager;
    private readonly IEmailService _emailService;
    private readonly ILogger<ClientsController> _logger;

    public ClientsController(
        IClientService clientService,
        IAuthService authService,
        UserManager<User> userManager,
        IEmailService emailService,
        ILogger<ClientsController> logger)
    {
        _clientService = clientService;
        _authService = authService;
        _userManager = userManager;
        _emailService = emailService;
        _logger = logger;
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

    private static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        try
        {
            var addr = new System.Net.Mail.MailAddress(email.Trim());
            return addr.Address == email.Trim();
        }
        catch (FormatException)
        {
            return false;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(int clientId, string clientEmail)
    {
        var freelancerId = await GetFreelancerIdAsync();
        if (freelancerId == null) return Challenge();

        if (!IsValidEmail(clientEmail))
        {
            TempData["ErrorMessage"] = "Enter a valid email address for the client.";
            return RedirectToAction(nameof(Index));
        }
        clientEmail = clientEmail.Trim();

        // Step 1: create the invite. This revokes the client's older invites,
        // so from here on the link must always reach the freelancer.
        string activationUrl;
        string clientName;
        bool baseUrlConfigured;
        try
        {
            var inviteLink = await _authService.GenerateClientInvitationLinkAsync(clientId, clientEmail, freelancerId);
            baseUrlConfigured = inviteLink.StartsWith("http");
            activationUrl = baseUrlConfigured
                ? inviteLink
                : $"{Request.Scheme}://{Request.Host}{inviteLink}";

            var client = await _clientService.GetClientByIdAsync(clientId, freelancerId);
            clientName = client?.CompanyName ?? "";
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "Invite refused for client {ClientId}", clientId);
            TempData["ErrorMessage"] = "Client not found or not yours.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not create invitation for client {ClientId}", clientId);
            TempData["ErrorMessage"] = "Could not create the invitation. Please try again.";
            return RedirectToAction(nameof(Index));
        }

        // Always show the link, whether or not the email goes out.
        TempData["InviteLink"] = activationUrl;
        TempData["InviteEmail"] = clientEmail;

        var host = Request.Host.Host;
        var isLocal = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                      || host == "127.0.0.1" || host == "::1" || host == "[::1]";
        if (!baseUrlConfigured && isLocal)
        {
            TempData["InviteLocalNote"] = "This link only works on your machine until App:BaseUrl is set.";
        }

        // Step 2: send the email.
        try
        {
            var safeName = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(clientName) ? "valued Client" : clientName);
            var safeUrl = WebUtility.HtmlEncode(activationUrl);

            var emailBody = $@"
        <div style='font-family: Arial, sans-serif; max-width: 600px; margin: auto; padding: 20px; border: 1px solid #e2e8f0; border-radius: 8px;'>
            <h2 style='color: #4f46e5;'>Welcome to FreelanceFlow!</h2>
            <p>Hello <strong>{safeName}</strong>,</p>
            <p>You have been invited to join the FreelanceFlow Client Portal. You can track your projects, view milestones, and manage invoices easily.</p>
            <div style='text-align: center; margin: 30px 0;'>
                <a href='{safeUrl}' style='background-color: #4f46e5; color: white; padding: 12px 24px; text-decoration: none; border-radius: 6px; font-weight: bold; display: inline-block;'>
                    Activate Your Account
                </a>
            </div>
            <p style='color: #64748b; font-size: 13px;'>If the button doesn't work, copy and paste this link in your browser:<br/><a href='{safeUrl}'>{safeUrl}</a></p>
        </div>";

            await _emailService.SendEmailAsync(clientEmail, "Invitation to FreelanceFlow Client Portal", emailBody);
            TempData["InviteStatus"] = "sent";
        }
        catch (EmailConfigurationException ex)
        {
            _logger.LogError(ex, "Email settings are not configured correctly");
            TempData["InviteStatus"] = "failed";
            TempData["ErrorMessage"] = "Email settings are missing or still placeholders. Set Email:SenderEmail and Email:Password. You can send the link below yourself.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send invitation email for client {ClientId}", clientId);
            TempData["InviteStatus"] = "failed";
            TempData["ErrorMessage"] = "Could not send the email. Check the server settings. You can send the link below yourself.";
        }

        return RedirectToAction(nameof(Index));
    }
}
