using App.BLL.Interfaces.Services;
using App.DAL.Data;
using App.DAL.Entities;
using App.DAL.Enums;
using App.Mvc.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace App.Mvc.Controllers;

public class AccountController : Controller
{

    private const string ResetEmailTemplate = """
         <!DOCTYPE html>
        <html><head><meta charset="utf-8"><meta name="color-scheme" content="dark light"></head>
        <body style="margin:0;padding:0;background-color:#0B1020;">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#0B1020;padding:32px 12px;">
        <tr><td align="center">
          <table role="presentation" width="480" cellpadding="0" cellspacing="0" style="max-width:480px;width:100%;font-family:Inter,Segoe UI,Arial,sans-serif;">
            <tr><td align="center" style="padding-bottom:20px;">
              <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                <td width="36" height="36" align="center" style="background-color:#4F46E5;border-radius:10px;color:#ffffff;font-size:20px;font-weight:700;font-family:Georgia,serif;">F</td>
                <td style="padding-left:10px;color:#F1F5F9;font-size:20px;font-weight:600;font-family:Georgia,serif;">FreelanceFlow</td>
              </tr></table>
            </td></tr>
            <tr><td style="background-color:#151B2E;border:1px solid #263050;border-radius:16px;padding:36px 32px;">
              <div style="color:#818CF8;font-size:12px;font-weight:600;letter-spacing:1.2px;text-transform:uppercase;padding-bottom:10px;">Password reset</div>
              <div style="color:#F1F5F9;font-size:24px;font-weight:700;line-height:1.3;padding-bottom:14px;">Reset your password</div>
              <div style="color:#A7B0C5;font-size:15px;line-height:1.6;padding-bottom:26px;">Hi There, we got a request to reset the password for your FreelanceFlow account. Tap the button to choose a new one.</div>
              <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                <td align="center" style="background-color:#4F46E5;border-radius:10px;"><a href="{LINK}" style="display:inline-block;padding:14px 28px;color:#ffffff;font-size:15px;font-weight:600;text-decoration:none;">Reset password</a></td>
              </tr></table>
              <div style="color:#A7B0C5;font-size:13px;line-height:1.6;padding-top:24px;">This link works once and expires in <b style="color:#F1F5F9;">1 hour</b>.</div>
              <div style="border-top:1px solid #263050;margin-top:26px;padding-top:18px;color:#7C86A0;font-size:12px;line-height:1.6;">Button not working? Copy this link into your browser:<br><a href="{LINK}" style="color:#818CF8;word-break:break-all;">{LINK}</a></div>
            </td></tr>
            <tr><td align="center" style="padding-top:20px;color:#7C86A0;font-size:12px;line-height:1.6;">Didn't ask for this? Ignore this email. Your password stays the same.<br>FreelanceFlow</td></tr>
          </table>
        </td></tr></table>
        </body></html>
        
        """;
    private const string VerifyEmailTemplate = """
      <!DOCTYPE html>
      <html><head><meta charset="utf-8"><meta name="color-scheme" content="dark light"></head>
      <body style="margin:0;padding:0;background-color:#0B1020;">
      <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#0B1020;padding:32px 12px;">
      <tr><td align="center">
        <table role="presentation" width="480" cellpadding="0" cellspacing="0" style="max-width:480px;width:100%;font-family:Inter,Segoe UI,Arial,sans-serif;">
          <tr><td align="center" style="padding-bottom:20px;">
            <table role="presentation" cellpadding="0" cellspacing="0"><tr>
              <td width="36" height="36" align="center" style="background-color:#4F46E5;border-radius:10px;color:#ffffff;font-size:20px;font-weight:700;font-family:Georgia,serif;">F</td>
              <td style="padding-left:10px;color:#F1F5F9;font-size:20px;font-weight:600;font-family:Georgia,serif;">FreelanceFlow</td>
            </tr></table>
          </td></tr>
          <tr><td style="background-color:#151B2E;border:1px solid #263050;border-radius:16px;padding:36px 32px;">
            <div style="color:#818CF8;font-size:12px;font-weight:600;letter-spacing:1.2px;text-transform:uppercase;padding-bottom:10px;">Email verification</div>
            <div style="color:#F1F5F9;font-size:24px;font-weight:700;line-height:1.3;padding-bottom:14px;">Verify your email</div>
            <div style="color:#A7B0C5;font-size:15px;line-height:1.6;padding-bottom:22px;">Hi There, use this 6-digit verification code to confirm your FreelanceFlow account:</div>
            <div style="background-color:#0B1020;border:1px solid #263050;border-radius:12px;padding:18px;text-align:center;color:#F1F5F9;font-size:32px;font-weight:700;letter-spacing:8px;font-family:monospace;">{CODE}</div>
            <div style="color:#A7B0C5;font-size:13px;line-height:1.6;padding-top:22px;">Enter this code on the verification page. This code expires shortly.</div>
          </td></tr>
          <tr><td align="center" style="padding-top:20px;color:#7C86A0;font-size:12px;line-height:1.6;">Didn't create this account? You can ignore this email.<br>FreelanceFlow</td></tr>
        </table>
      </td></tr></table>
      </body></html>
      """;

    private readonly SignInManager<User> _signInManager;
    private readonly UserManager<User> _userManager;
    private readonly IAuthService _authService;
    private readonly IEmailService _emailService;
    private readonly AppDbContext _context;

    public AccountController(
        SignInManager<User> signInManager,
        UserManager<User> userManager,
        IAuthService authService,
        AppDbContext context,
        IEmailService emailService)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _authService = authService;
        _context = context;
        _emailService = emailService;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToDashboard();
        }
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["HideSidebar"] = true;
        return View(new LoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["HideSidebar"] = true;
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        if (!user.IsActive)
        {
            ModelState.AddModelError(string.Empty, "Your account has been deactivated. Please contact support.");
            return View(model);
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            ModelState.AddModelError(string.Empty, "Too many failed attempts. Please try again in 10 minutes.");
            return View(model);
        }

        if (!await _userManager.CheckPasswordAsync(user, model.Password))
        {
            await _userManager.AccessFailedAsync(user);
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(user.UserName!, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.IsNotAllowed)
        {
            var token = await _authService.GenerateValidEmailTokenAsync(model.Email);
            if (!string.IsNullOrWhiteSpace(token))
            {

                string htmlbody = VerifyEmailTemplate.Replace("{CODE}", System.Net.WebUtility.HtmlEncode(token));
                try
                {
                    await _emailService.SendEmailAsync(model.Email, "Confirmed Email Code", htmlbody);
                    TempData["SuccessMessage"] = "We sent a 6-digit code to your email.";
                }
                catch
                {
                    TempData["ErrorMessage"] = "Could not send email right now. Try Resend.";
                }

            }
            return RedirectToAction(nameof(VerifyEmail), new { email = model.Email.Trim().ToLowerInvariant() });
        }

        if (result.Succeeded)
        {
            if (user.Role == UserRole.Admin && user.MustChangePassword)
            {
                return RedirectToAction(nameof(ChangePassword));
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }


            return RedirectToDashboard(user.Role);
        }

        ModelState.AddModelError(string.Empty, "Invalid email or password.");
        return View(model);
    }

    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToDashboard();
        }
        ViewData["HideSidebar"] = true;
        return View(new RegisterViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        ViewData["HideSidebar"] = true;
        if (!ModelState.IsValid)
            return View(model);

        var success = await _authService.RegisterFreelancerAsync(model.FullName, model.Email, model.Password);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, "An account with this email address already exists.");
            return View(model);
        }

        var token = await _authService.GenerateValidEmailTokenAsync(model.Email);
        if (!string.IsNullOrWhiteSpace(token))
        {

            string htmlbody = VerifyEmailTemplate.Replace("{CODE}", System.Net.WebUtility.HtmlEncode(token));
            try
            {
                await _emailService.SendEmailAsync(model.Email, "Confirmed Email Code", htmlbody);
                TempData["SuccessMessage"] = "We sent a 6-digit code to your email.";
            }
            catch
            {
                TempData["ErrorMessage"] = "Could not send email right now. Try Resend.";
            }
        }
        return RedirectToAction(nameof(VerifyEmail), new { email = model.Email.Trim().ToLowerInvariant() });
    }

    [HttpGet]
    public async Task<IActionResult> ClientInvite(string token)
    {
        ViewData["HideSidebar"] = true;
        if (string.IsNullOrWhiteSpace(token))
        {
            return BadRequest("Invalid invitation token.");
        }

        var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var invitation = await _context.Invitation
            .Include(i => i.Client)
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash && i.UsedAtUtc == null && i.RevokedAtUtc == null);

        if (invitation == null || invitation.ExpiresAtUtc < DateTime.UtcNow || invitation.Client.IsDeleted)
        {
            ViewBag.ErrorMessage = "This invitation is invalid or has expired.";
            return View("InviteError");
        }

        return View(new RegisterClientByInviteViewModel
        {
            Token = token,
            Email = invitation.Email
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ClientInvite(RegisterClientByInviteViewModel model)
    {
        ViewData["HideSidebar"] = true;
        if (!ModelState.IsValid)
            return View(model);

        var success = await _authService.RegisterClientByInvitationTokenAsync(model.Token, model.Name, model.Password);
        if (success)
        {
            TempData["SuccessMessage"] = "Your client portal account was created successfully! Please sign in.";
            return RedirectToAction(nameof(Login));
        }

        ModelState.AddModelError(string.Empty, "Unable to complete registration. The invitation may have expired or already been used.");
        return View(model);
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword()
    {
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
            return Challenge();

        var success = await _authService.ChangePasswordAsync(user.Id, model.OldPassword, model.NewPassword);
        if (success)
        {
            TempData["SuccessMessage"] = "Password changed successfully!";
            return RedirectToDashboard(user.Role);
        }

        ModelState.AddModelError(string.Empty, "Incorrect current password or invalid new password.");
        return View(model);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData["SuccessMessage"] = "You have been logged out.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        ViewData["HideSidebar"] = true;
        return View();
    }

    private IActionResult RedirectToDashboard(UserRole? role = null)
    {
        if (role == null)
        {
            if (User.IsInRole("Admin")) role = UserRole.Admin;
            else if (User.IsInRole("Client")) role = UserRole.Client;
            else role = UserRole.Freelancer;
        }

        return role switch
        {
            UserRole.Admin => RedirectToAction("Index", "Admin"),
            UserRole.Client => RedirectToAction("Index", "Portal"),
            _ => RedirectToAction("Index", "Home")
        };
    }

    [HttpGet]
    public async Task<IActionResult> ForgotPassword()
    {
        ViewData["HideSidebar"] = true;
        return View(new ForgotPasswordViewModel { });
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var token = await _authService.GeneratePasswordResetTokenAsync(model.Email);
        if (!string.IsNullOrWhiteSpace(token))
        {
            var resetUrl = Url.Action(
                 nameof(ResetPassword),
                 "Account",
                 new { email = model.Email.Trim().ToLowerInvariant(), token },
                 protocol: Request.Scheme
                );
            var htmlbody = ResetEmailTemplate.Replace("{LINK}", System.Net.WebUtility.HtmlEncode(resetUrl));
            try
            {
                await _emailService.SendEmailAsync(model.Email, "Reset your password", htmlbody);
            }
            catch
            {
                TempData["ErrorMessage"] = "Could not send email right now. Try Resend again.";
            }
        }

        TempData["SuccessMessage"] = "If an account with that email exists, a password reset link has been sent.";
        return RedirectToAction("Login", "Account");
    }
    [HttpGet]
    public async Task<IActionResult> ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            return BadRequest();
        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var result = await _authService.ResetPasswordAsync(model.Email, model.Token, model.NewPassword);
        if (result)
        {
            TempData["SuccessMessage"] = "Your password has been set successfully. Please sign in.";
            return RedirectToAction(nameof(Login));
        }
        ModelState.AddModelError("", "This link is invalid or has expired.");
        return View(model);


    }

    [HttpGet]
    public IActionResult VerifyEmail(string? email)
    {
        ViewData["HideSidebar"] = true;
        if (string.IsNullOrWhiteSpace(email)) return RedirectToAction(nameof(Login));

        return View(new VerifyEmailViewModel { Email = email });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailViewModel model)
    {
        ViewData["HideSidebar"] = true;
        if (!ModelState.IsValid) return View(model);

        var isValid = await _authService.ValidEmailTokenAsync(model.Email, model.Code);
        if (isValid)
        {
            TempData["SuccessMessage"] = "Email verified successfully! Please sign in.";
            return RedirectToAction(nameof(Login));
        }
        ModelState.AddModelError(string.Empty, "Invalid or expired verification code.");
        return View(model);
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")] 
    public async Task<IActionResult> ResendCode(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return RedirectToAction(nameof(Login));
        var cleanEmail = email.Trim().ToLowerInvariant();
        var token = await _authService.GenerateValidEmailTokenAsync(cleanEmail);
        if (!string.IsNullOrWhiteSpace(token))
        {
            string htmlbody = VerifyEmailTemplate.Replace("{CODE}", System.Net.WebUtility.HtmlEncode(token));
            try
            {
                await _emailService.SendEmailAsync(cleanEmail, "Confirmed Email Code", htmlbody);
                TempData["SuccessMessage"] = "A new 6-Digit Code has been sent to your email";
            }
            catch
            {
                TempData["ErrorMessage"] = "Could not send email right now. Try Resend again.";
            }
        }
        else
        {
            TempData["SuccessMessage"] = "If this email is pending verification, a new code has been sent.";
        }
        return RedirectToAction(nameof(VerifyEmail), new { email = cleanEmail });
    }
}

