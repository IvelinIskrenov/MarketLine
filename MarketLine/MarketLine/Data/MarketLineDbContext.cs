using Microsoft.EntityFrameworkCore;
using MarketLine.Models;
using MarketLine.Security;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace MarketLine.Data
{
    public class MarketLineDbContext : IdentityDbContext<User>
    {
        public MarketLineDbContext(DbContextOptions<MarketLineDbContext> options) : base(options) { }

        public DbSet<Item> Items { get; set; }

        public DbSet<ItemVariant> ItemVariants { get; set; }

        public DbSet<Category> Categories { get; set; }

        public DbSet<Address> Addresses { get; set; }

        public DbSet<Order> Orders { get; set; }

        public DbSet<OrderLine> OrderLines { get; set; }

        public DbSet<WishlistItem> WishlistItems { get; set; }

        public DbSet<PromoCode> PromoCodes { get; set; }

        public DbSet<Courier> Couriers { get; set; }

        public DbSet<ShippingSettings> ShippingSettings { get; set; }

        public DbSet<SitePage> SitePages { get; set; }

        public DbSet<StockAlert> StockAlerts { get; set; }

        public DbSet<ProductQuestion> ProductQuestions { get; set; }

        public DbSet<SupportTicket> SupportTickets { get; set; }

        public DbSet<SupportMessage> SupportMessages { get; set; }

        public DbSet<ProductView> ProductViews { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.Entity<Category>().HasData(
                new Category { Id = 1, Name = "Лице" },
                new Category { Id = 2, Name = "Тяло" },
                new Category { Id = 3, Name = "Хранително добавки" }
                );

            base.OnModelCreating(builder);

            builder.Entity<Category>()
                .HasOne(c => c.Parent)
                .WithMany(c => c.Children)
                .HasForeignKey(c => c.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<PromoCode>()
                .HasIndex(p => p.Code)
                .IsUnique();

            builder.Entity<PromoCode>()
                .Property(p => p.Value)
                .HasColumnType("decimal(18,2)");

            builder.Entity<PromoCode>()
                .Property(p => p.MinSubTotal)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Courier>()
                .Property(c => c.Price)
                .HasColumnType("decimal(18,2)");

            builder.Entity<ShippingSettings>()
                .Property(s => s.DefaultPrice)
                .HasColumnType("decimal(18,2)");

            builder.Entity<ShippingSettings>()
                .Property(s => s.FreeOver)
                .HasColumnType("decimal(18,2)");

            builder.Entity<SitePage>()
                .HasIndex(p => p.Key)
                .IsUnique();

            builder.Entity<Address>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<WishlistItem>()
                .HasIndex(w => new { w.UserId, w.ItemId })
                .IsUnique();

            builder.Entity<WishlistItem>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(w => w.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<WishlistItem>()
                .HasOne(w => w.Item)
                .WithMany()
                .HasForeignKey(w => w.ItemId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Order>()
                .HasIndex(o => o.OrderNumber)
                .IsUnique();

            builder.Entity<Order>()
                .Property(o => o.SubTotal)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Order>()
                .Property(o => o.PromoDiscount)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Order>()
                .Property(o => o.Shipping)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Order>()
                .Property(o => o.Total)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Order>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<Order>()
                .HasMany(o => o.Lines)
                .WithOne(l => l.Order)
                .HasForeignKey(l => l.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<OrderLine>()
                .Property(l => l.UnitPrice)
                .HasColumnType("decimal(18,2)");

            builder.Entity<Item>()
                .HasMany(i => i.Variants)
                .WithOne(v => v.Item)
                .HasForeignKey(v => v.ItemId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<OrderLine>()
                .HasOne<ItemVariant>()
                .WithMany()
                .HasForeignKey(l => l.VariantId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<StockAlert>()
                .HasOne(alert => alert.Item)
                .WithMany()
                .HasForeignKey(alert => alert.ItemId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<StockAlert>()
                .HasOne(alert => alert.Variant)
                .WithMany()
                .HasForeignKey(alert => alert.VariantId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<StockAlert>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(alert => alert.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<StockAlert>()
                .Property(alert => alert.Email)
                .HasMaxLength(InputLimits.Email);

            builder.Entity<ProductQuestion>()
                .HasOne(question => question.Item)
                .WithMany()
                .HasForeignKey(question => question.ItemId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<ProductQuestion>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(question => question.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<ProductQuestion>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(question => question.AnsweredByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<SupportTicket>()
                .HasIndex(ticket => ticket.TicketNumber)
                .IsUnique();

            builder.Entity<SupportTicket>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(ticket => ticket.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<SupportTicket>()
                .HasMany(ticket => ticket.Messages)
                .WithOne(message => message.Ticket)
                .HasForeignKey(message => message.TicketId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<SupportMessage>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(message => message.UserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<ProductView>()
                .HasIndex(view => new { view.UserId, view.ViewedAt });

            builder.Entity<ProductView>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(view => view.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<ProductView>()
                .HasOne(view => view.Item)
                .WithMany()
                .HasForeignKey(view => view.ItemId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
