namespace Domain.Listings;

public sealed record ListingPhoto(ListingId ListingId, string ContentType, byte[] Content);
