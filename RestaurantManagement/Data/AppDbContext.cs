using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Models;

namespace RestaurantManagement.Data;

public partial class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<ContactMessage> ContactMessages { get; set; }

    public virtual DbSet<Customer> Customers { get; set; }

    public virtual DbSet<CustomerOrder> CustomerOrders { get; set; }

    public virtual DbSet<Delivery> Deliveries { get; set; }

    public virtual DbSet<MenuCategory> MenuCategories { get; set; }

    public virtual DbSet<MenuItem> MenuItems { get; set; }

    public virtual DbSet<MenuPriceAudit> MenuPriceAudits { get; set; }

    public virtual DbSet<OrderDetail> OrderDetails { get; set; }

    public virtual DbSet<Panel> Panels { get; set; }

    public virtual DbSet<PanelAccess> PanelAccesses { get; set; }

    public virtual DbSet<Payment> Payments { get; set; }

    public virtual DbSet<Receipt> Receipts { get; set; }

    public virtual DbSet<Role> Roles { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<VerificationToken> VerificationTokens { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContactMessage>(entity =>
        {
            entity.HasKey(e => e.MessageId);

            entity.ToTable("ContactMessage");

            entity.Property(e => e.MessageText).HasMaxLength(1000);
            entity.Property(e => e.SentAt).HasDefaultValueSql("(sysdatetime())", "DF_ContactMessage_SentAt");
            entity.Property(e => e.Subject).HasMaxLength(150);

            entity.HasOne(d => d.Customer).WithMany(p => p.ContactMessages)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ContactMessage_Customer");
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customer");

            entity.HasIndex(e => e.UserId, "UQ_Customer_UserId").IsUnique();

            entity.Property(e => e.DefaultAddress).HasMaxLength(250);
            entity.Property(e => e.Phone).HasMaxLength(20);

            entity.HasOne(d => d.User).WithOne(p => p.Customer)
                .HasForeignKey<Customer>(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Customer_User");
        });

        modelBuilder.Entity<CustomerOrder>(entity =>
        {
            entity.HasKey(e => e.OrderId);

            entity.ToTable("CustomerOrder");

            entity.HasIndex(e => e.OrderNo, "UQ_CustomerOrder_OrderNo").IsUnique();

            entity.Property(e => e.OrderDate).HasDefaultValueSql("(sysdatetime())", "DF_CustomerOrder_OrderDate");
            entity.Property(e => e.OrderNo).HasMaxLength(30);
            entity.Property(e => e.OrderType)
                .HasMaxLength(20)
                .HasDefaultValue("Delivery", "DF_CustomerOrder_OrderType");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Pending", "DF_CustomerOrder_Status");
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Customer).WithMany(p => p.CustomerOrders)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CustomerOrder_Customer");
        });

        modelBuilder.Entity<Delivery>(entity =>
        {
            entity.ToTable("Delivery");

            entity.HasIndex(e => e.OrderId, "UQ_Delivery_OrderId").IsUnique();

            entity.Property(e => e.Address).HasMaxLength(250);
            entity.Property(e => e.DeliveryCharge).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.DeliveryType)
                .HasMaxLength(20)
                .HasDefaultValue("Standard", "DF_Delivery_Type");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Pending", "DF_Delivery_Status");

            entity.HasOne(d => d.Order).WithOne(p => p.Delivery)
                .HasForeignKey<Delivery>(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Delivery_CustomerOrder");
        });

        modelBuilder.Entity<MenuCategory>(entity =>
        {
            entity.HasKey(e => e.CategoryId);

            entity.ToTable("MenuCategory");

            entity.HasIndex(e => e.CategoryName, "UQ_MenuCategory_Name").IsUnique();

            entity.Property(e => e.CategoryName).HasMaxLength(100);
        });

        modelBuilder.Entity<MenuItem>(entity =>
        {
            entity.HasKey(e => e.ItemId);

            entity.ToTable("MenuItem");

            entity.Property(e => e.ImageUrl).HasMaxLength(250);
            entity.Property(e => e.IsAvailable).HasDefaultValue(true, "DF_MenuItem_IsAvailable");
            entity.Property(e => e.ItemName).HasMaxLength(100);
            entity.Property(e => e.Price).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Category).WithMany(p => p.MenuItems)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MenuItem_MenuCategory");
        });

        modelBuilder.Entity<MenuPriceAudit>(entity =>
        {
            entity.HasKey(e => e.AuditId);

            entity.ToTable("MenuPriceAudit");

            entity.Property(e => e.ChangedAt).HasDefaultValueSql("(sysdatetime())", "DF_MenuPriceAudit_ChangedAt");
            entity.Property(e => e.NewPrice).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.OldPrice).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Item).WithMany(p => p.MenuPriceAudits)
                .HasForeignKey(d => d.ItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MenuPriceAudit_MenuItem");
        });

        modelBuilder.Entity<OrderDetail>(entity =>
        {
            entity.HasKey(e => e.DetailId);

            entity.ToTable("OrderDetail", table => table.UseSqlOutputClause(false));

            entity.Property(e => e.UnitPrice).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Item).WithMany(p => p.OrderDetails)
                .HasForeignKey(d => d.ItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderDetail_MenuItem");

            entity.HasOne(d => d.Order).WithMany(p => p.OrderDetails)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderDetail_CustomerOrder");
        });

        modelBuilder.Entity<Panel>(entity =>
        {
            entity.ToTable("Panel");

            entity.HasIndex(e => e.PanelName, "UQ_Panel_PanelName").IsUnique();

            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Panel_IsActive");
            entity.Property(e => e.PanelName).HasMaxLength(100);
        });

        modelBuilder.Entity<PanelAccess>(entity =>
        {
            entity.HasKey(e => e.AccessId);

            entity.ToTable("PanelAccess");

            entity.HasOne(d => d.Panel).WithMany(p => p.PanelAccesses)
                .HasForeignKey(d => d.PanelId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_PanelAccess_Panel");

            entity.HasOne(d => d.Role).WithMany(p => p.PanelAccesses)
                .HasForeignKey(d => d.RoleId)
                .HasConstraintName("FK_PanelAccess_Role");

            entity.HasOne(d => d.User).WithMany(p => p.PanelAccesses)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("FK_PanelAccess_User");
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("Payment");

            entity.Property(e => e.Amount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Method).HasMaxLength(30);
            entity.Property(e => e.PaymentDate).HasDefaultValueSql("(sysdatetime())", "DF_Payment_Date");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Pending", "DF_Payment_Status");

            entity.HasOne(d => d.Order).WithMany(p => p.Payments)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Payment_CustomerOrder");
        });

        modelBuilder.Entity<Receipt>(entity =>
        {
            entity.ToTable("Receipt");

            entity.HasIndex(e => e.OrderId, "UQ_Receipt_OrderId").IsUnique();

            entity.HasIndex(e => e.ReceiptNo, "UQ_Receipt_ReceiptNo").IsUnique();

            entity.Property(e => e.DeliveryCharge).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.ReceiptNo).HasMaxLength(30);
            entity.Property(e => e.Subtotal).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Tax).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Order).WithOne(p => p.Receipt)
                .HasForeignKey<Receipt>(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Receipt_CustomerOrder");

            entity.HasOne(d => d.Payment).WithMany(p => p.Receipts)
                .HasForeignKey(d => d.PaymentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Receipt_Payment");
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.ToTable("Role");

            entity.HasIndex(e => e.RoleName, "UQ_Role_RoleName").IsUnique();

            entity.Property(e => e.RoleName).HasMaxLength(50);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("User");

            entity.HasIndex(e => e.Email, "UQ_User_Email").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())", "DF_User_CreatedAt");
            entity.Property(e => e.Email).HasMaxLength(150);
            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.PasswordHash).HasMaxLength(255);

            entity.HasOne(d => d.Role).WithMany(p => p.Users)
                .HasForeignKey(d => d.RoleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_User_Role");
        });

        modelBuilder.Entity<VerificationToken>(entity =>
        {
            entity.HasKey(e => e.TokenId);

            entity.ToTable("VerificationToken");

            entity.HasIndex(e => e.LinkToken, "UQ_VerificationToken_Link").IsUnique();

            entity.Property(e => e.LinkToken).HasMaxLength(100);
            entity.Property(e => e.OtpCode).HasMaxLength(6);

            entity.HasOne(d => d.User).WithMany(p => p.VerificationTokens)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_VerificationToken_User");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
