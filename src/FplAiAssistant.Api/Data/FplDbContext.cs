using FplAiAssistant.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FplAiAssistant.Api.Data;

/// <summary>
/// Local SQLite copy of the FPL player/team data. Rebuilt wholesale by
/// <c>FplDataService.RefreshAsync</c>; everything else reads it.
/// </summary>
/// <remarks>
/// The schema is created with <c>EnsureCreated()</c>, which does not alter an existing
/// database file. After changing this model, delete <c>fplai*.db</c> and refresh the data
/// (or switch to EF Core migrations).
/// </remarks>
public class FplDbContext : DbContext
{
    public FplDbContext(DbContextOptions<FplDbContext> options) : base(options)
    {
    }

    public DbSet<Player> Players => Set<Player>();

    public DbSet<Team> Teams => Set<Team>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).ValueGeneratedNever();
            entity.Property(t => t.Name).HasMaxLength(100);
            entity.Property(t => t.ShortName).HasMaxLength(10);
        });

        modelBuilder.Entity<Player>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).ValueGeneratedNever();
            entity.Property(p => p.Price).HasPrecision(4, 1);
            entity.Property(p => p.Form).HasPrecision(4, 1);
            entity.Property(p => p.SelectedByPercent).HasPrecision(5, 1);

            // Most queries filter by position (player list, retrieval, transfer search).
            entity.HasIndex(p => p.Position);

            entity.Property(p => p.WebName).HasMaxLength(100);
            entity.Property(p => p.FirstName).HasMaxLength(100);
            entity.Property(p => p.SecondName).HasMaxLength(100);

            entity.HasOne(p => p.Team)
                  .WithMany(t => t.Players)
                  .HasForeignKey(p => p.TeamId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
