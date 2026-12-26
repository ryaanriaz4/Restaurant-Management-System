using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RestaurantManagement.Controllers;
using RestaurantManagement.Data;
using RestaurantManagement.Services;
using CustomerUser = RestaurantManagement.Models.User;

const string resetAdminArgument = "--reset-admin-password";

var resetAdminPassword = args.Contains(resetAdminArgument, StringComparer.Ordinal);

var webArguments = args
    .Where(argument => !string.Equals(argument, resetAdminArgument, StringComparison.Ordinal))
    .ToArray();

var builder = WebApplication.CreateBuilder(webArguments);

builder.Services.AddControllers();
builder.Services.AddMemoryCache();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IVerificationService, VerificationService>();
builder.Services.AddScoped<IMenuItemService, MenuItemService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IReceiptService, ReceiptService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IDeliveryService, DeliveryService>();
builder.Services.AddScoped<IPanelAdminService, PanelAdminService>();
builder.Services.AddScoped<IContactService, ContactService>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();

builder.Services.AddKhayyamAccountSession();
builder.Services.AddKhayyamAdminSession();

builder.Services.TryAddScoped<IPasswordHasher<CustomerUser>, PasswordHasher<CustomerUser>>();

var app = builder.Build();

if (resetAdminPassword)
{
    await using (app)
    {
        Environment.ExitCode = await AdminPasswordReset.RunAsync(app.Services);
    }

    return;
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var env = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
        .CreateLogger("Database");

    await DbInitializer.InitializeAsync(db, env, logger);
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();