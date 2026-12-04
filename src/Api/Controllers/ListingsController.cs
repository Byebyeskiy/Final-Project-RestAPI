using Api.Dtos;
using Api.Modules;
using Api.Modules.Errors;
using Microsoft.AspNetCore.Authorization;
using Application.Common.Interfaces.Queries;
using Application.Listings.Commands;
using Domain.Listings;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[Route("listings")]
[ApiController]
public class ListingsController(ISender sender, IListingQueries queries, IAuthorizationService authorization)
    : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ListingDto>> GetListing(Guid id, CancellationToken cancellationToken)
    {
        var result = await queries.GetById(new ListingId(id), cancellationToken);
        return result.Match<ActionResult<ListingDto>>(
            game => ListingDto.FromDomainModel(game),
            () => NotFound());
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ListingDto>>> GetListings(CancellationToken cancellationToken)
    {
        var games = await queries.GetAll(cancellationToken);
        return Ok(games.Select(ListingDto.FromDomainModel).ToList());
    }

    [HttpGet("{id:guid}/photo")]
    [Produces("image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPhoto(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        var canModerate = (await authorization.AuthorizeAsync(User, ClerkAuthentication.AdminPolicy)).Succeeded;
        var photo = await queries.GetPhoto(new ListingId(id), canModerate, cancellationToken);
        if (photo is null)
        {
            return NotFound();
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.ContentType);
    }

    [HttpPost]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<ActionResult<ListingDto>> CreateListing(
        [FromBody] CreateListingDto request, CancellationToken cancellationToken)
    {
        (string ContentType, byte[] Content)? photo = null;
        if (request.Photo is { } content)
        {
            var contentType = ListingPhotoFormat.Detect(content);
            if (contentType is null)
            {
                ModelState.AddModelError(nameof(request.Photo), "Вибери фото JPEG, PNG або WebP розміром до 2 МБ.");
                return ValidationProblem(ModelState);
            }

            photo = (contentType, content);
        }

        var result = await sender.Send(new CreateListingCommand(
            request.Title, request.Price, request.AvailableSince, request.Category, request.Quantity, photo),
            cancellationToken);

        return result.Match<ActionResult<ListingDto>>(
            game =>
            {
                var dto = ListingDto.FromDomainModel(game);
                return CreatedAtAction(nameof(GetListing), new { id = dto.Id }, dto);
            },
            error => ListingErrorFactory.Create(error));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ListingDto>> UpdateListing(
        Guid id, [FromBody] UpdateListingDto request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new UpdateListingCommand(
            new ListingId(id), request.Title, request.Price, request.AvailableSince, request.Category),
            cancellationToken);

        return result.Match<ActionResult<ListingDto>>(
            game => Ok(ListingDto.FromDomainModel(game)),
            error => ListingErrorFactory.Create(error));
    }

    [Authorize(Policy = ClerkAuthentication.AdminPolicy)]
    [HttpPost("{id:guid}/approve")]
    public Task<ActionResult<ListingDto>> ApproveListing(Guid id, CancellationToken cancellationToken)
        => Moderate(new ModerateListingCommand(new ListingId(id), ListingStatus.Approved), cancellationToken);

    [Authorize(Policy = ClerkAuthentication.AdminPolicy)]
    [HttpPost("{id:guid}/reject")]
    public Task<ActionResult<ListingDto>> RejectListing(
        Guid id, [FromBody] RejectListingDto request, CancellationToken cancellationToken)
        => Moderate(new ModerateListingCommand(new ListingId(id), ListingStatus.Rejected, request.Reason),
            cancellationToken);

    private async Task<ActionResult<ListingDto>> Moderate(
        ModerateListingCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.Match<ActionResult<ListingDto>>(
            listing => Ok(ListingDto.FromDomainModel(listing)),
            error => ListingErrorFactory.Create(error));
    }

    [HttpPost("{id:guid}/reservations")]
    [ProducesResponseType<ListingReservationDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ListingReservationDto>> ReserveListing(
        Guid id, [FromBody] ReserveListingDto request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ReserveListingCommand(new ListingId(id), request.Quantity),
            cancellationToken);
        return result.Match<ActionResult<ListingReservationDto>>(
            reservation => StatusCode(StatusCodes.Status201Created, ListingReservationDto.FromDomainModel(reservation)),
            error => ListingErrorFactory.Create(error));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteListing(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new DeleteListingCommand(new ListingId(id)), cancellationToken);
        return result.Match<IActionResult>(_ => NoContent(), ListingErrorFactory.Create);
    }
}
