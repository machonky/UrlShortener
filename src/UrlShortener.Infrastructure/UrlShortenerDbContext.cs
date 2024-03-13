using Microsoft.EntityFrameworkCore;
using UrlShortener.Domain.Shared;
using UrlShortener.Domain.ShortenedUrls;

namespace UrlShortener.Infrastructure;

public class UrlShortenerDbContext : DbContext
{
    public UrlShortenerDbContext(DbContextOptions options)
        : base(options)
    { }

    public DbSet<ShortenedUrl> ShortenedUrls { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ShortenedUrl>(builder =>
        {
            builder.Property(x => x.Code)
                .HasMaxLength(UrlShortenerConsts.ShortCodeMaxLength);

            builder.HasIndex(x => x.Code)
                .IsUnique();
        });
    }

    public void ApplyMigrations() => Database.Migrate();
}
