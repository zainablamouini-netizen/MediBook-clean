using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebApplication2.Models;

/** local account class for application handling **/
namespace MediBook.Services;

public static class LocalAccountPasswordReset
{
    public static async Task RunAsync(IServiceProvider services)
    {
        if (Console.IsInputRedirected)
        {
            throw new InvalidOperationException(
                "Run this command from an interactive terminal so the new password can be entered privately.");
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var users = await userManager.Users
            .Where(user => user.Email != null)
            .OrderBy(user => user.Email)
            .ToListAsync();
        var accounts = new List<(ApplicationUser User, IList<string> Roles)>();

        foreach (var account in users)
        {
            var accountRoles = await userManager.GetRolesAsync(account);
            if (accountRoles.Any(role => role is "Admin" or "Patient"))
            {
                accounts.Add((account, accountRoles));
            }
        }

        if (accounts.Count == 0)
        {
            throw new InvalidOperationException("No Admin or Patient accounts were found.");
        }

        Console.WriteLine("Available accounts:");
        foreach (var (account, accountRoles) in accounts)
        {
            var supportedRoles = accountRoles.Where(role => role is "Admin" or "Patient");
            Console.WriteLine($"- {account.Email} ({string.Join(", ", supportedRoles)})");
        }

        Console.Write("Account email (leave empty to cancel): ");
        var email = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            Console.WriteLine("Password reset cancelled.");
            return;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            throw new InvalidOperationException("No account was found for that email address.");
        }

        var roles = await userManager.GetRolesAsync(user);
        if (!roles.Any(role => role is "Admin" or "Patient"))
        {
            throw new InvalidOperationException(
                "This command can reset Patient or Admin accounts only.");
        }

        var password = ReadPassword("New password: ");
        var confirmation = ReadPassword("Confirm new password: ");
        if (password.Length == 0 || !string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The passwords are empty or do not match.");
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await userManager.ResetPasswordAsync(user, token, password);
        if (!resetResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Password reset failed: "
                + string.Join("; ", resetResult.Errors.Select(error => error.Description)));
        }

        var lockoutResult = await userManager.SetLockoutEndDateAsync(user, null);
        if (!lockoutResult.Succeeded)
        {
            throw new InvalidOperationException(
                "The password was changed, but the account lockout could not be cleared: "
                + string.Join("; ", lockoutResult.Errors.Select(error => error.Description)));
        }

        var failedCountResult = await userManager.ResetAccessFailedCountAsync(user);
        if (!failedCountResult.Succeeded)
        {
            throw new InvalidOperationException(
                "The password was changed, but the failed sign-in count could not be reset: "
                + string.Join("; ", failedCountResult.Errors.Select(error => error.Description)));
        }

        Console.WriteLine("Password updated successfully.");
    }

    private static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        var password = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }
}
