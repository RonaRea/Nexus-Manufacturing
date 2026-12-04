using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Nexus.Web.Data;

public class Participant
{
    public int Id { get; set; }
    [MaxLength(80)] public string Username { get; set; } = "";
    [MaxLength(500)] public string PasswordHash { get; set; } = "";
    [MaxLength(32)] public string Role { get; set; } = "Inspector";
}
public class ProductionLine
{
    [Key, MaxLength(80)] public string LineId { get; set; } = "LINE-01";
    [MaxLength(32)] public string Status { get; set; } = "Running";
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
    [MaxLength(80)] public string UpdatedBy { get; set; } = "system";
    [MaxLength(500)] public string Reason { get; set; } = "";
}
public sealed class NexusDbContext(DbContextOptions<NexusDbContext> options) : DbContext(options)
{
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<ProductionLine> ProductionLines => Set<ProductionLine>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Participant>().HasIndex(x => x.Username).IsUnique();
        b.Entity<ProductionLine>().HasKey(x => x.LineId);
    }
}
public static class SeedData
{
    public static async Task InitializeAsync(
        NexusDbContext db,
        bool development,
        string? bootstrapUsername,
        string? bootstrapPassword,
        string? developmentDemoPassword)
    {
        var hasParticipants = await db.Participants.AnyAsync();
        if (!hasParticipants && development && !string.IsNullOrWhiteSpace(developmentDemoPassword))
        {
            var hasher = new PasswordHasher<Participant>();
            foreach (var (name, role) in new[] { ("inspector", "Inspector"), ("qa.manager", "QAManager"), ("admin", "SystemAdmin") })
            {
                var user = new Participant { Username = name, Role = role };
                user.PasswordHash = hasher.HashPassword(user, developmentDemoPassword);
                db.Participants.Add(user);
            }
        }
        else if (!hasParticipants && !development && !string.IsNullOrWhiteSpace(bootstrapUsername) && !string.IsNullOrWhiteSpace(bootstrapPassword))
        {
            var admin = new Participant { Username = bootstrapUsername.Trim(), Role = "SystemAdmin" };
            admin.PasswordHash = new PasswordHasher<Participant>().HashPassword(admin, bootstrapPassword);
            db.Participants.Add(admin);
        }
        if (!await db.ProductionLines.AnyAsync()) db.ProductionLines.Add(new ProductionLine());
        await db.SaveChangesAsync();
    }
}
