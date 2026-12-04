using Domain.Listings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class ListingPhotosConfiguration : IEntityTypeConfiguration<ListingPhoto>
{
    public void Configure(EntityTypeBuilder<ListingPhoto> builder)
    {
        builder.HasKey(photo => photo.ListingId);
        builder.Property(photo => photo.ListingId)
            .HasConversion(id => id.Value, value => new ListingId(value))
            .ValueGeneratedNever();
        builder.Property(photo => photo.ContentType).HasMaxLength(16);
        builder.HasOne<Listing>().WithOne()
            .HasForeignKey<ListingPhoto>(photo => photo.ListingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
