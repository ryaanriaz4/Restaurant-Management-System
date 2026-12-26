# Khayyam Restaurant Management System

Khayyam is a restaurant ordering and management website built with ASP.NET Core, Entity Framework Core, SQL Server, HTML, CSS, and JavaScript.

Customers can browse the menu, add dishes to their cart, place orders, and view their order history. Administrators use a separate sign-in to manage the menu, orders, payments, deliveries, and receipts.

## 1. Install the prerequisites

This guide uses Windows and PowerShell.

- [Git for Windows](https://git-scm.com/download/win)
- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [SQL Server Express](https://www.microsoft.com/en-us/sql-server/sql-server-downloads)
- [SQL Server Management Studio (SSMS)](https://learn.microsoft.com/en-us/ssms/install/install)

Install the **.NET SDK** to build and run the project. SQL Server Express runs the database, and SSMS lets you connect to it and execute the setup script.

Check that Git and the .NET SDK are available:

```powershell
git --version
dotnet --list-sdks
```

The SDK list should include a `10.0` version.

## 2. Clone the repository

On GitHub, open the repository and copy its HTTPS URL from **Code**. Replace the placeholder below with that URL:

```powershell
git clone **https://github.com/ryaanriaz4/Restaurant-Management-System** KhayyamRestaurant
Set-Location .\KhayyamRestaurant
```

Run the remaining PowerShell commands from this folder.

## 3. Set up SQL Server

1. Install SQL Server Express. If the installer asks for a named instance, use `SQLEXPRESS` to match the default project configuration.
2. Open SSMS and connect to `localhost\SQLEXPRESS` using **Windows Authentication**. If you installed a different instance, use its actual server name.
3. In SSMS, open `SQLQuery1.sql` from the cloned repository.
4. Confirm that you are connected to a **fresh local development instance**, then execute the script.
5. Refresh **Databases** in Object Explorer. You should see `RestaurantManagementSystem`.

> **Warning:** `SQLQuery1.sql` creates the database if needed, then drops and recreates existing project tables. Running it again against a database you already use can erase customer accounts, orders, payments, and menu changes. Use a fresh development database for initial setup.

The script includes sample menu data. A fresh database will have those sample rows. Additional dishes, image links, and other records from an existing database need to be added separately.

To verify the database in SSMS, run:

```sql
USE [RestaurantManagementSystem];
GO

SELECT COUNT(*) AS MenuItems
FROM dbo.MenuItem;
```

## 4. Configure the database connection

Open `RestaurantManagement/appsettings.json`. The default connection string uses SQL Server Express and Windows Authentication:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=localhost\\SQLEXPRESS;Database=RestaurantManagementSystem;Trusted_Connection=True;TrustServerCertificate=True;"
}
```

If you connected to a different server in SSMS, replace only the `Server` value with that name. In JSON, write a named instance with two backslashes, for example `MYPC\\SQLEXPRESS`.

Run the app under a Windows account that has access to the database. The certificate setting shown here is for local development.

## 5. Configure Gmail for customer email verification

Before testing customer sign-up and email verification, configure a Gmail account to send verification messages. Leave `EmailSettings:Email` and `EmailSettings:Password` blank in the committed `appsettings.json`.

```json
"EmailSettings": {
  "Email": "",
  "Password": "",
  "Host": "smtp.gmail.com",
  "Port": 587
}
```

From the repository root, use .NET User Secrets to store your Gmail address and app password locally:

```powershell
$project = '.\RestaurantManagement\RestaurantManagement.csproj'

dotnet user-secrets init --project $project
if ($LASTEXITCODE -ne 0) { throw 'Could not initialize User Secrets.' }

$gmailAddress = (Read-Host 'Gmail address used to send verification emails').Trim()
$gmailPassword = Read-Host 'Gmail app password' -AsSecureString

try {
    $smtpCredential = [System.Net.NetworkCredential]::new('', $gmailPassword)

    @{
        'EmailSettings:Email' = $gmailAddress
        'EmailSettings:Password' = ($smtpCredential.Password -replace '\s', '')
    } | ConvertTo-Json -Compress | dotnet user-secrets set --project $project

    if ($LASTEXITCODE -ne 0) { throw 'Could not save Gmail credentials.' }
}
finally {
    Remove-Variable gmailAddress, gmailPassword, smtpCredential -ErrorAction SilentlyContinue
}
```

Use a Gmail **app password** for the sending account. The `http` launch profile runs in the `Development` environment, where the app reads its local User Secrets.

## 6. Run the website

From the repository root:

```powershell
dotnet restore .\RestaurantManagement\RestaurantManagement.csproj
dotnet run --project .\RestaurantManagement\RestaurantManagement.csproj --launch-profile http
```

Leave the terminal open and visit [http://localhost:5057](http://localhost:5057). If the terminal prints a different listening URL, use that URL.

| Page | Local URL |
|---|---|
| Home | [http://localhost:5057](http://localhost:5057) |
| Public menu | [http://localhost:5057/public_menu.html](http://localhost:5057/public_menu.html) |
| Customer sign-up | [http://localhost:5057/signup.html](http://localhost:5057/signup.html) |
| Admin panel | [http://localhost:5057/admin.html](http://localhost:5057/admin.html) |

Use customer sign-up to create a customer account. Use a separately provisioned administrator account for the Admin Panel. Adding the `Admin` role to the database during SQL setup does not itself create an administrator account. For a fresh team setup, ask the project maintainer how the current version provisions its initial administrator.

Press **Ctrl+C** in the running terminal to stop the application.

## Troubleshooting

| Problem | What to check |
|---|---|
| SQL Server connection fails | Confirm the SQL Server service is running and the server name in `appsettings.json` matches the one that works in SSMS. |
| An error says `Invalid object name` | Confirm the connection uses `RestaurantManagementSystem` and the setup script completed against that instance. Avoid rerunning the reset script on a database with existing data. |
| Verification emails do not arrive | Run with the `http` launch profile, confirm both Gmail settings were added to User Secrets, and check the app terminal for SMTP errors. |
| The browser cannot connect | Keep `dotnet run` running and open the URL printed in the terminal. |
| Menu photos are missing | Check that the files exist in `RestaurantManagement/wwwroot/images` and that the database points to the correct paths. For hosted photos, check that the saved HTTPS URL opens the image. |
| The fresh menu differs from the demo | The SQL setup script seeds sample dishes. Add any additional dishes and photo links through the Admin Panel or use the team's current seed script. |

## Project structure

```text
README.md
SQLQuery1.sql
RestaurantManagement/
├── Controllers/
├── Data/
├── Models/
├── Services/
├── Properties/
│   └── launchSettings.json
├── wwwroot/
│   ├── css/
│   ├── images/
│   └── Website pages
├── appsettings.json
├── Program.cs
└── RestaurantManagement.csproj
```

Keep source code, website assets, and database setup scripts in Git. Store Gmail credentials locally and keep generated `bin/` and `obj/` folders, local backups, and database exports containing customer data out of the repository.
