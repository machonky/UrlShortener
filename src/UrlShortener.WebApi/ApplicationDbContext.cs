using Microsoft.EntityFrameworkCore;
using UrlShortener.WebApi.Entities;
using UrlShortener.WebApi.Services;

namespace UrlShortener.WebApi;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions options) 
        : base(options)
    {}

    public DbSet<ShortenedUrl> ShortenedUrls { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ShortenedUrl>(builder => 
        {
            builder.Property(x => x.Code)
                .HasMaxLength(UrlShorteningService.NumberOfCharsInShortLink);

            builder.HasIndex(x => x.Code)
                .IsUnique();                
        });
    }
}
