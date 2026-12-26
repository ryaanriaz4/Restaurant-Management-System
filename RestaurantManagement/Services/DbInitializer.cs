using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public static class DbInitializer
{
    public static async Task InitializeAsync(AppDbContext db, IWebHostEnvironment env, ILogger logger)
    {
        try
        {
            if (!await db.Database.CanConnectAsync())
            {
                logger.LogError("Cannot open the RestaurantManagementSystem database. Run SQLQuery1.sql in SSMS, then start the app again.");
                return;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SQL Server is not reachable. Start SQLEXPRESS, run SQLQuery1.sql, then start the app again.");
            return;
        }

        await ApplyScriptAsync(db, env, logger);
        await SeedAsync(db, logger);
    }

    private static async Task ApplyScriptAsync(AppDbContext db, IWebHostEnvironment env, ILogger logger)
    {
        var path = Path.Combine(env.ContentRootPath, "Scripts", "02_triggers_and_procedures.sql");
        if (!File.Exists(path))
        {
            logger.LogWarning("Database script not found at {Path}", path);
            return;
        }

        var script = await File.ReadAllTextAsync(path);
        var batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        var connectionString = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            return;

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync();
        }

        logger.LogInformation("Applied triggers, views, and stored procedures.");
    }

    private static async Task SeedAsync(AppDbContext db, ILogger logger)
    {
        await EnsureUserAsync(db, "admin@khayyam.com", "Admin@123", "Khayyam Admin", "Admin", onboarded: true);
        await EnsureUserAsync(db, "customer@khayyam.com", "Customer@123", "Demo Customer", "Customer", onboarded: true, phone: "03001234567", address: "12 Mall Road, Lahore");

        var adminRole = await db.Roles.FirstAsync(r => r.RoleName == "Admin");
        var customerRole = await db.Roles.FirstAsync(r => r.RoleName == "Customer");
        var adminPanel = await db.Panels.FirstAsync(p => p.PanelName == "Admin Panel");
        var customerPanel = await db.Panels.FirstAsync(p => p.PanelName == "Customer Panel");
        await EnsureAccessAsync(db, adminPanel.PanelId, adminRole.RoleId, null);
        await EnsureAccessAsync(db, customerPanel.PanelId, customerRole.RoleId, null);

        await EnsureCategoryAsync(db, "Desserts");
        await EnsureCategoryAsync(db, "Breads");
        await EnsureItemAsync(db, "Starters", "Seekh Kebab", 650);
        await EnsureItemAsync(db, "Main Course", "Chicken Biryani", 450);
        await EnsureItemAsync(db, "Main Course", "Beef Nihari", 520);
        await EnsureItemAsync(db, "Breads", "Garlic Naan", 80);
        await EnsureItemAsync(db, "Desserts", "Gulab Jamun", 200);
        await EnsureItemAsync(db, "Drinks", "Mango Lassi", 180);

        if (!await db.CustomerOrders.AnyAsync())
            await SeedSampleOrdersAsync(db);

        logger.LogInformation("Demo accounts are ready. Admin: admin@khayyam.com / Admin@123. Customer: customer@khayyam.com / Customer@123.");
    }

    private static async Task EnsureUserAsync(AppDbContext db, string email, string password, string name, string roleName, bool onboarded, string? phone = null, string? address = null)
    {
        var existing = await db.Users.Include(u => u.Customer).FirstOrDefaultAsync(u => u.Email == email);
        if (existing != null)
        {
            if (existing.Customer != null && onboarded && !existing.Customer.OnboardingDone)
            {
                existing.Customer.OnboardingDone = true;
                existing.Customer.Phone ??= phone;
                existing.Customer.DefaultAddress ??= address;
                await db.SaveChangesAsync();
            }
            return;
        }

        var role = await db.Roles.FirstAsync(r => r.RoleName == roleName);
        var user = new User
        {
            RoleId = role.RoleId,
            FullName = name,
            Email = email,
            IsVerified = true,
            CreatedAt = DateTime.Now
        };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        if (roleName == "Customer")
        {
            db.Customers.Add(new Customer
            {
                UserId = user.UserId,
                Phone = phone,
                DefaultAddress = address,
                OnboardingDone = onboarded
            });
            await db.SaveChangesAsync();
        }
    }

    private static async Task EnsureAccessAsync(AppDbContext db, int panelId, int? roleId, int? userId)
    {
        var exists = await db.PanelAccesses.AnyAsync(a => a.PanelId == panelId && a.RoleId == roleId && a.UserId == userId);
        if (exists)
            return;
        db.PanelAccesses.Add(new PanelAccess { PanelId = panelId, RoleId = roleId, UserId = userId });
        await db.SaveChangesAsync();
    }

    private static async Task EnsureCategoryAsync(AppDbContext db, string name)
    {
        if (await db.MenuCategories.AnyAsync(c => c.CategoryName == name))
            return;
        db.MenuCategories.Add(new MenuCategory { CategoryName = name });
        await db.SaveChangesAsync();
    }

    private static async Task EnsureItemAsync(AppDbContext db, string category, string name, decimal price)
    {
        if (await db.MenuItems.AnyAsync(i => i.ItemName == name))
            return;
        var cat = await db.MenuCategories.FirstAsync(c => c.CategoryName == category);
        db.MenuItems.Add(new MenuItem
        {
            CategoryId = cat.CategoryId,
            ItemName = name,
            Price = price,
            IsAvailable = true
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedSampleOrdersAsync(AppDbContext db)
    {
        var customer = await db.Customers.Include(c => c.User).FirstAsync(c => c.User.Email == "customer@khayyam.com");
        var items = await db.MenuItems.Where(i => i.IsAvailable).Take(6).ToListAsync();
        if (items.Count == 0)
            return;

        var samples = new (int daysAgo, string status, string method, bool pay)[]
        {
            (12, "Delivered", "Cash", true),
            (9, "Delivered", "Card", true),
            (6, "Delivered", "Online Wallet", true),
            (3, "Delivered", "Card", true),
            (1, "Preparing", "Cash", true),
            (0, "Pending", "Cash", false)
        };

        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            var first = items[index % items.Count];
            var second = items[(index + 1) % items.Count];
            var when = DateTime.Today.AddDays(-sample.daysAgo).AddHours(13 + index);

            var order = new CustomerOrder
            {
                CustomerId = customer.CustomerId,
                OrderNo = $"ORD-DEMO-{1001 + index}",
                OrderDate = when,
                OrderType = index % 2 == 0 ? "Delivery" : "Takeaway",
                Status = sample.pay ? "Pending" : sample.status,
                TotalAmount = 0
            };
            db.CustomerOrders.Add(order);
            await db.SaveChangesAsync();

            db.OrderDetails.Add(new OrderDetail { OrderId = order.OrderId, ItemId = first.ItemId, Quantity = 1 + (index % 2), UnitPrice = first.Price });
            db.OrderDetails.Add(new OrderDetail { OrderId = order.OrderId, ItemId = second.ItemId, Quantity = 1, UnitPrice = second.Price });
            await db.SaveChangesAsync();

            var subtotal = (1 + (index % 2)) * first.Price + second.Price;
            order.TotalAmount = subtotal;

            decimal charge = 0;
            if (order.OrderType == "Delivery")
            {
                var express = index % 3 == 0;
                charge = express ? BillingRules.ExpressCharge : BillingRules.StandardCharge;
                db.Deliveries.Add(new Delivery
                {
                    OrderId = order.OrderId,
                    Address = customer.DefaultAddress ?? "12 Mall Road, Lahore",
                    DeliveryType = express ? "Express" : "Standard",
                    DeliveryCharge = charge,
                    Status = sample.status == "Pending" ? "Pending" : sample.status
                });
            }

            if (sample.pay)
            {
                var tax = BillingRules.Tax(subtotal);
                var payment = new Payment
                {
                    OrderId = order.OrderId,
                    Method = sample.method,
                    Amount = subtotal + tax + charge,
                    Status = "Pending",
                    PaymentDate = when
                };
                db.Payments.Add(payment);
                await db.SaveChangesAsync();
                payment.Status = "Paid";
                await db.SaveChangesAsync();

                db.Receipts.Add(new Receipt
                {
                    OrderId = order.OrderId,
                    PaymentId = payment.PaymentId,
                    ReceiptNo = $"RCP-DEMO-{1001 + index}",
                    Subtotal = subtotal,
                    Tax = tax,
                    DeliveryCharge = charge,
                    TotalAmount = subtotal + tax + charge
                });
            }

            order.Status = sample.status;
            if (order.OrderType == "Delivery")
            {
                var delivery = await db.Deliveries.FirstAsync(d => d.OrderId == order.OrderId);
                delivery.Status = sample.status == "Confirmed" ? "Pending" : (BillingRules.DeliveryStatuses.Contains(sample.status) ? sample.status : "Pending");
            }
            await db.SaveChangesAsync();
        }
    }
}
