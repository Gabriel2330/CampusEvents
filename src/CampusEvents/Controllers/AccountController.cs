using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CampusEvents.Controllers;

[Authorize]
public class AccountController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : Controller
{
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("account-post")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = new ApplicationUser
        {
            DisplayName = model.DisplayName.Trim(),
            Email = model.Email,
            UserName = model.Email
        };
        var result = await userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        TempData["SuccessMessage"] = "Account created. Sign in to continue.";
        return RedirectToAction(nameof(EventsController.Index), "Events");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        var model = new LoginViewModel { ReturnUrl = returnUrl };
        NormalizeReturnUrl(model);
        return View(model);
    }

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("account-post")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        NormalizeReturnUrl(model);
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is not null)
        {
            var result = await signInManager.PasswordSignInAsync(
                user, model.Password, isPersistent: false, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                return model.ReturnUrl is { } returnUrl
                    ? LocalRedirect(returnUrl)
                    : RedirectToAction(nameof(EventsController.Index), "Events");
            }
        }

        ModelState.AddModelError(string.Empty, "Invalid login attempt.");
        return View(model);
    }

    private void NormalizeReturnUrl(LoginViewModel model)
    {
        if (!Url.IsLocalUrl(model.ReturnUrl))
        {
            model.ReturnUrl = null;
            // The input Tag Helper prefers attempted values in ModelState to the model.
            ModelState.Remove(nameof(LoginViewModel.ReturnUrl));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(EventsController.Index), "Events");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        var view = View();
        view.StatusCode = StatusCodes.Status403Forbidden;
        return view;
    }
}
