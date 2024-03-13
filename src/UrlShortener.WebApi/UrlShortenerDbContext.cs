using Microsoft.EntityFrameworkCore;
using UrlShortener.Domain.ShortenedUrls;
using UrlShortener.WebApi.Services;

namespace UrlShortener.WebApi;

public class UrlShortenerDbContext : DbContext
{
    public UrlShortenerDbContext(DbContextOptions options) 
        : base(options)
    {}

    public DbSet<ShortenedUrl> ShortenedUrls { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ShortenedUrl>(builder => 
        {
            builder.Property(x => x.Code)
                .HasMaxLength(UrlShorteningService.ShortCodeMaxLength);

            builder.HasIndex(x => x.Code)
                .IsUnique();                
        });
    }
}
