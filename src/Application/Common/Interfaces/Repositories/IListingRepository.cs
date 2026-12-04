using Domain.Listings;
using LanguageExt;

namespace Application.Common.Interfaces.Repositories;

public interface IListingRepository
{
    Task<Option<Listing>> GetById(ListingId id, CancellationToken cancellationToken);
    Task<Option<Listing>> GetByTitle(string title, CancellationToken cancellationToken);
    Task<Listing> Add(Listing listing, CancellationToken cancellationToken, ListingPhoto? photo = null);
    Task<Listing> Update(Listing listing, CancellationToken cancellationToken);
    Task<bool> TryModerate(ListingId id, ListingStatus status, string? rejectionReason,
        CancellationToken cancellationToken);
    Task<Option<ListingReservation>> TryReserve(ListingId id, int quantity, CancellationToken cancellationToken);
    Task Delete(Listing listing, CancellationToken cancellationToken);
}
