using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Api.Dtos;
using Domain.Listings;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Tests.Common;
using Tests.Data.Listings;
using Xunit;

namespace Api.Tests.Integration.Listings;

public sealed class ListingsControllerTests(IntegrationTestWebFactory factory)
    : BaseIntegrationTest(factory), IClassFixture<IntegrationTestWebFactory>, IAsyncLifetime
{
    private readonly IntegrationTestWebFactory _factory = factory;
    private const string Route = "listings";
    private readonly Listing _existing = ListingTestData.Existing();

    public async Task InitializeAsync()
    {
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.CreateSessionToken());
        Context.Listings.Add(_existing);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await Context.ListingReservations.ExecuteDeleteAsync();
        await Context.Listings.ExecuteDeleteAsync();
        Context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task ShouldCreateListing()
    {
        // Arrange
        var game = ListingTestData.NewGame();
        var request = new CreateListingDto(game.Title, game.Price, game.AvailableSince, game.Category);

        // Act
        using var response = await Client.PostAsJsonAsync(Route, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto = await response.Content.ReadFromJsonAsync<ListingDto>();
        dto.Should().NotBeNull();
        var id = new ListingId(dto!.Id);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == id);
        saved.Should().BeEquivalentTo(new { request.Title, request.Price, request.AvailableSince, request.Category });
        saved.Status.Should().Be(ListingStatus.Pending);
        dto.Status.Should().Be(nameof(ListingStatus.Pending));
        using var readResponse = await Client.GetAsync(response.Headers.Location);
        readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var readDto = await readResponse.Content.ReadFromJsonAsync<ListingDto>();
        readDto.Should().BeEquivalentTo(dto, options => options.Excluding(listing => listing.CreatedAt));
        readDto!.CreatedAt.Should().BeCloseTo(dto.CreatedAt, TimeSpan.FromMicroseconds(1));
    }

    [Fact]
    public async Task ShouldShowListingPhotoToEveryoneAfterApproval()
    {
        // Arrange
        var game = ListingTestData.NewGame();
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aXioAAAAASUVORK5CYII=");
        var request = new CreateListingDto(game.Title, game.Price, game.AvailableSince, game.Category, Photo: png);
        using var anonymous = _factory.CreateClient();

        // Act
        using var created = await Client.PostAsJsonAsync(Route, request);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var listing = (await created.Content.ReadFromJsonAsync<ListingDto>())!;
        using var hiddenPhoto = await anonymous.GetAsync(listing.PhotoUrl);
        using var moderationPhoto = await Client.GetAsync(listing.PhotoUrl);
        using var approved = await Client.PostAsync($"{Route}/{listing.Id}/approve", null);
        using var publishedPhoto = await anonymous.GetAsync(listing.PhotoUrl);

        // Assert
        listing.PhotoUrl.Should().Be($"/{Route}/{listing.Id}/photo");
        hiddenPhoto.StatusCode.Should().Be(HttpStatusCode.NotFound);
        moderationPhoto.StatusCode.Should().Be(HttpStatusCode.OK);
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        publishedPhoto.StatusCode.Should().Be(HttpStatusCode.OK);
        publishedPhoto.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await publishedPhoto.Content.ReadAsByteArrayAsync()).Should().Equal(png);
    }

    [Fact]
    public async Task ShouldRejectUnsupportedListingPhoto()
    {
        // Arrange
        var game = ListingTestData.NewGame();
        var request = new CreateListingDto(game.Title, game.Price, game.AvailableSince, game.Category,
            Photo: "<svg/>"u8.ToArray());

        // Act
        using var response = await Client.PostAsJsonAsync(Route, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Context.Listings.AnyAsync(listing => listing.Title == request.Title)).Should().BeFalse();
    }

    [Fact]
    public async Task ShouldNotCreateListingBecauseTitleAlreadyTaken()
    {
        // Arrange
        var request = new CreateListingDto(_existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category);

        // Act
        using var response = await Client.PostAsJsonAsync(Route, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var saved = await Context.Listings.AsNoTracking().SingleAsync();
        saved.Id.Should().Be(_existing.Id);
        saved.Should().BeEquivalentTo(new { _existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category });
    }

    [Fact]
    public async Task ShouldNotCreateListingBecauseRequestIsInvalid()
    {
        // Arrange
        var request = new CreateListingDto("", 0, default, (ListingCategory)999);

        // Act
        using var response = await Client.PostAsJsonAsync(Route, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var saved = await Context.Listings.AsNoTracking().SingleAsync();
        saved.Id.Should().Be(_existing.Id);
        saved.Should().BeEquivalentTo(new { _existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category });
    }

    [Fact]
    public async Task ShouldUpdateListing()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var game = ListingTestData.Updated();
        var request = new UpdateListingDto(game.Title, game.Price, game.AvailableSince, game.Category);

        // Act
        using var response = await Client.PutAsJsonAsync(path, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<ListingDto>();
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        dto.Should().Be(ListingDto.FromDomainModel(saved));
        saved.Should().BeEquivalentTo(request);
    }

    [Fact]
    public async Task ShouldNotUpdateListingBecauseTitleAlreadyTaken()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var other = ListingTestData.NewGame();
        Context.Listings.Add(other);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
        var request = new UpdateListingDto(other.Title, other.Price, other.AvailableSince, other.Category);

        // Act
        using var response = await Client.PutAsJsonAsync(path, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        var second = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == other.Id);
        saved.Should().BeEquivalentTo(new { _existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category });
        second.Should().BeEquivalentTo(new { other.Title, other.Price, other.AvailableSince, other.Category });
    }

    [Fact]
    public async Task ShouldNotUpdateListingBecauseListingNotFound()
    {
        // Arrange
        var path = $"{Route}/{ListingId.New()}";
        var game = ListingTestData.Updated();
        var request = new UpdateListingDto(game.Title, game.Price, game.AvailableSince, game.Category);

        // Act
        using var response = await Client.PutAsJsonAsync(path, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Should().BeEquivalentTo(new { _existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category });
    }

    [Fact]
    public async Task ShouldDeleteListing()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";

        // Act
        using var response = await Client.DeleteAsync(path);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Context.Listings.AnyAsync(listing => listing.Id == _existing.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task ShouldNotDeleteListingBecauseListingNotFound()
    {
        // Arrange
        var path = $"{Route}/{ListingId.New()}";

        // Act
        using var response = await Client.DeleteAsync(path);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Should().BeEquivalentTo(new { _existing.Title, _existing.Price, _existing.AvailableSince, _existing.Category });
    }

    [Fact]
    public async Task ShouldApprovePendingListing()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var approvalPath = $"{path}/approve";

        // Act
        using var response = await Client.PostAsync(approvalPath, null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<ListingDto>();
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        dto!.Status.Should().Be(nameof(ListingStatus.Approved));
        saved.Status.Should().Be(ListingStatus.Approved);
    }

    [Fact]
    public async Task ShouldRejectPendingListingWithReason()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        const string reason = "Add a clearer description";
        var request = new RejectListingDto(reason);

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/reject", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<ListingDto>();
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        dto.Should().Be(ListingDto.FromDomainModel(saved));
        saved.Status.Should().Be(ListingStatus.Rejected);
        saved.RejectionReason.Should().Be(reason);
    }

    [Fact]
    public async Task ShouldRequireRejectionReason()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var request = new RejectListingDto(" ");

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/reject", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Status.Should().Be(ListingStatus.Pending);
    }

    [Fact]
    public async Task ShouldReturnNotFoundWhenModeratingMissingListing()
    {
        // Arrange
        var path = $"{Route}/{ListingId.New()}/approve";

        // Act
        using var response = await Client.PostAsync(path, null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Status.Should().Be(ListingStatus.Pending);
    }

    [Fact]
    public async Task ShouldAcceptOnlyOneConcurrentModerationDecision()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var request = new RejectListingDto("Missing details");

        // Act
        var responses = await Task.WhenAll(
            Client.PostAsync($"{path}/approve", null),
            Client.PostAsJsonAsync($"{path}/reject", request));
        using var approved = responses[0];
        using var rejected = responses[1];

        // Assert
        new[] { approved.StatusCode, rejected.StatusCode }.Should()
            .BeEquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Status.Should().Be(approved.IsSuccessStatusCode ? ListingStatus.Approved : ListingStatus.Rejected);
    }

    [Theory]
    [InlineData("approve", "missing", HttpStatusCode.Unauthorized)]
    [InlineData("reject", "missing", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "malformed", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "expired", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "wrong-issuer", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "wrong-origin", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "wrong-signature", HttpStatusCode.Unauthorized)]
    [InlineData("approve", "member", HttpStatusCode.Forbidden)]
    [InlineData("reject", "member", HttpStatusCode.Forbidden)]
    public async Task ShouldEnforceClerkModerationPolicy(string action, string credential, HttpStatusCode expected)
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var request = new RejectListingDto("Missing information");
        var token = credential switch
        {
            "missing" => null,
            "malformed" => "invalid-token",
            "expired" => _factory.CreateSessionToken(expired: true),
            "wrong-issuer" => _factory.CreateSessionToken(issuer: "https://other-issuer.example"),
            "wrong-origin" => _factory.CreateSessionToken(authorizedParty: "https://other-origin.example"),
            "wrong-signature" => _factory.CreateSessionToken(useUntrustedKey: true),
            "member" => _factory.CreateSessionToken(IntegrationTestWebFactory.MemberUserId),
            _ => throw new ArgumentOutOfRangeException(nameof(credential))
        };
        Client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/{action}", request);
        using var catalogResponse = await Client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(expected);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.Status.Should().Be(ListingStatus.Pending);
        catalogResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ShouldReserveApprovedListingAndDecreaseStock()
    {
        // Arrange
        var game = ListingTestData.NewGame();
        var createRequest = new CreateListingDto(game.Title, game.Price, game.AvailableSince, game.Category, Quantity: 3);
        using var created = await Client.PostAsJsonAsync(Route, createRequest);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var listing = await created.Content.ReadFromJsonAsync<ListingDto>();
        listing!.AvailableQuantity.Should().Be(3);
        var path = $"{Route}/{listing.Id}";
        using var approved = await Client.PostAsync($"{path}/approve", null);
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var request = new ReserveListingDto(2);

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/reservations", request);
        using var read = await Client.GetAsync(path);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var receipt = await response.Content.ReadFromJsonAsync<ListingReservationDto>();
        var stored = await Context.ListingReservations.AsNoTracking().SingleAsync();
        receipt!.Id.Should().Be(stored.Id);
        stored.ListingId.Value.Should().Be(listing.Id);
        stored.Quantity.Should().Be(request.Quantity);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(item => item.Id == stored.ListingId);
        saved.AvailableQuantity.Should().Be(1);
        var updated = await read.Content.ReadFromJsonAsync<ListingDto>();
        updated!.AvailableQuantity.Should().Be(1);
    }

    [Fact]
    public async Task ShouldRejectReservationForPendingListing()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        var request = new ReserveListingDto(1);

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/reservations", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.AvailableQuantity.Should().Be(1);
        (await Context.ListingReservations.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.BadRequest)]
    [InlineData(2, HttpStatusCode.Conflict)]
    public async Task ShouldRejectInvalidOrUnavailableQuantity(int quantity, HttpStatusCode expectedStatus)
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        using var approved = await Client.PostAsync($"{path}/approve", null);
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var request = new ReserveListingDto(quantity);

        // Act
        using var response = await Client.PostAsJsonAsync($"{path}/reservations", request);

        // Assert
        response.StatusCode.Should().Be(expectedStatus);
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.AvailableQuantity.Should().Be(1);
        (await Context.ListingReservations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ShouldReturnNotFoundWhenReservingUnknownListing()
    {
        // Arrange
        var path = $"{Route}/{ListingId.New()}/reservations";
        var request = new ReserveListingDto(1);

        // Act
        using var response = await Client.PostAsJsonAsync(path, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Context.ListingReservations.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ShouldAllowOnlyOneConcurrentReservationForLastUnit()
    {
        // Arrange
        var path = $"{Route}/{_existing.Id}";
        using var approved = await Client.PostAsync($"{path}/approve", null);
        approved.StatusCode.Should().Be(HttpStatusCode.OK);
        var request = new ReserveListingDto(1);

        // Act
        var responses = await Task.WhenAll(
            Client.PostAsJsonAsync($"{path}/reservations", request),
            Client.PostAsJsonAsync($"{path}/reservations", request));
        using var first = responses[0];
        using var second = responses[1];
        using var delete = await Client.DeleteAsync(path);

        // Assert
        new[] { first.StatusCode, second.StatusCode }.Should()
            .BeEquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict });
        var saved = await Context.Listings.AsNoTracking().SingleAsync(listing => listing.Id == _existing.Id);
        saved.AvailableQuantity.Should().Be(0);
        var reservation = await Context.ListingReservations.AsNoTracking().SingleAsync();
        reservation.ListingId.Should().Be(_existing.Id);
        reservation.Quantity.Should().Be(1);
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
