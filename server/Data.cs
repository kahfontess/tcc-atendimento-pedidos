using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Atendimento;

public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "user";
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoreId { get; set; }
    public Account Store { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public int PriceCents { get; set; }
    public int Stock { get; set; }
    public bool Active { get; set; } = true;
    public int Version { get; set; }
}

public class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Account Customer { get; set; } = null!;
    public Guid StoreId { get; set; }
    public Account Store { get; set; } = null!;
    public string Status { get; set; } = "received";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int TotalCents { get; set; }
    public int Version { get; set; }
    public List<OrderItem> Items { get; set; } = [];
}

public class OrderItem
{
    public int Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Name { get; set; } = "";
    public int UnitPriceCents { get; set; }
    public int Quantity { get; set; }
}

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>().HasIndex(a => a.NormalizedEmail).IsUnique();
        model.Entity<Product>().HasOne(p => p.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Product>().Property(p => p.Version).IsConcurrencyToken();
        model.Entity<Product>().ToTable(t => {
            t.HasCheckConstraint("CK_Product_Price", "PriceCents BETWEEN 1 AND 10000000");
            t.HasCheckConstraint("CK_Product_Stock", "Stock BETWEEN 0 AND 1000000");
        });
        model.Entity<Order>().HasOne(o => o.Customer).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Order>().HasOne(o => o.Store).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Order>().Property(o => o.Version).IsConcurrencyToken();
        model.Entity<OrderItem>().HasOne(i => i.Product).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}

public record RegisterInput(string? Name, string? Email, string? Password, string? Role);
public record LoginInput(string? Email, string? Password);
public record ProductInput(string? Name, string? Category, int PriceCents, int Stock, int Version = 0);
public record CartItem(Guid ProductId, int Quantity);
public record OrderInput(List<CartItem>? Items);
public record StatusInput(string? Status, int Version);

public static class Rules
{
    public static bool EmailValid(string? email) => email is { Length: <= 254 }
        && !email.Contains('\r') && !email.Contains('\n') && new EmailAddressAttribute().IsValid(email.Trim());
    public static bool TextValid(string? text, int min, int max) => text?.Trim().Length >= min
        && text.Trim().Length <= max && !text.Any(char.IsControl);
    public static bool ProductValid(ProductInput input) => TextValid(input.Name, 2, 120)
        && (string.IsNullOrEmpty(input.Category) || TextValid(input.Category, 1, 60))
        && input.PriceCents is >= 1 and <= 10000000 && input.Stock is >= 0 and <= 1000000;
    public static bool TransitionAllowed(string current, string next) => (current, next) switch
    {
        ("received", "preparing" or "cancelled") => true,
        ("preparing", "ready" or "cancelled") => true,
        ("ready", "completed") => true,
        _ => false
    };
    public static object PublicUser(Account user) => new { user.Id, user.Name, user.Email, user.Role };
    public static object PublicProduct(Product p) => new {
        p.Id, p.StoreId, StoreName = p.Store.Name, p.Name, p.Category, p.PriceCents, p.Stock, p.Version
    };
    public static object PublicOrder(Order o) => new {
        o.Id, o.StoreId, StoreName = o.Store.Name, CustomerName = o.Customer.Name,
        o.Status, o.CreatedAt, o.TotalCents, o.Version,
        Items = o.Items.Select(i => new { i.ProductId, i.Name, i.UnitPriceCents, i.Quantity })
    };
}
