using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public static class AdminPasswordReset
{
    private const string AdminEmail = "admin@khayyam.com";

    public static async Task<int> RunAsync(IServiceProvider services)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Run the password reset in an interactive terminal.");
            return 1;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var matches = await db.Users.AsNoTracking()
            .Where(user => user.Email == AdminEmail
                && user.IsVerified
                && user.Role.RoleName == "Admin")
            .Take(2)
            .ToListAsync();

        if (matches.Count != 1)
        {
            Console.Error.WriteLine(
                $"Expected exactly one verified Admin account for {AdminEmail}. Password was not changed.");
            return 1;
        }

        var admin = matches[0];

        Console.WriteLine($"Resetting the password for {AdminEmail}.");
        var password = ReadPassword("New password: ");
        var confirmation = ReadPassword("Confirm new password: ");

        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
        {
            Console.Error.WriteLine("Choose a password with at least 12 characters.");
            return 1;
        }

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("The passwords do not match.");
            return 1;
        }

        var hasher = scope.ServiceProvider.GetService<IPasswordHasher<User>>()
            ?? new PasswordHasher<User>();

        var newHash = hasher.HashPassword(admin, password);

        var updated = await db.Users
            .Where(user => user.UserId == admin.UserId
                && user.IsVerified
                && user.Role.RoleName == "Admin"
                && user.PasswordHash == admin.PasswordHash)
            .ExecuteUpdateAsync(update =>
                update.SetProperty(user => user.PasswordHash, newHash));

        if (updated != 1)
        {
            Console.Error.WriteLine("The admin account changed during the reset. Run the command again.");
            return 1;
        }

        Console.WriteLine("Admin password updated. Start the site normally and sign in through Admin Panel.");
        return 0;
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