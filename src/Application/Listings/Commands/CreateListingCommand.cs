using Application.Common.Interfaces.Repositories;
using Application.Listings.Exceptions;
using Domain.Listings;
using LanguageExt;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Application.Listings.Commands;

public sealed record CreateListingCommand(string Title, decimal Price, DateTime AvailableSince,
    ListingCategory Category, int Quantity = 1, (string ContentType, byte[] Content)? Photo = null)
    : IRequest<Either<ListingException, Listing>>;

public sealed class CreateListingCommandHandler(IListingRepository repository, ILogger<CreateListingCommandHandler> logger)
    : IRequestHandler<CreateListingCommand, Either<ListingException, Listing>>
{
    public async Task<Either<ListingException, Listing>> Handle(CreateListingCommand request, CancellationToken cancellationToken)
    {
        var id = ListingId.New();
        try
        {
            var duplicate = await repository.GetByTitle(request.Title, cancellationToken);
            return await duplicate.Match<Task<Either<ListingException, Listing>>>(
                game => Task.FromResult<Either<ListingException, Listing>>(
                    new ListingAlreadyExistsException(game.Id, request.Title)),
                async () =>
                {
                    var listing = Listing.New(id, request.Title, request.Price, request.AvailableSince,
                        request.Category, request.Quantity, hasPhoto: request.Photo.HasValue);
                    var photo = request.Photo is { } upload
                        ? new ListingPhoto(id, upload.ContentType, upload.Content)
                        : null;
                    return await repository.Add(listing, cancellationToken, photo);
                });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Listing operation failed for {ListingId}", id);
            return new ListingUnhandledException(id, exception);
        }
    }
}
