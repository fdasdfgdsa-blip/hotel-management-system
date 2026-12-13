using System.Net;
using System.Net.Http.Json;
using HotelManagement.Contracts;

namespace HotelManagement.IntegrationTests;

public sealed class HotelWorkflowTests
{
    private static readonly Guid RoomId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    private static readonly Guid BreakfastId = Guid.Parse("33333333-3333-3333-3333-333333333301");

    [Fact]
    public async Task BookingAndServicesPersistAndCancellationReleasesRoom()
    {
        using var factory = new HotelApiFactory();
        using var client = factory.CreateClient();
        var guestResponse = await client.PostAsJsonAsync("/api/guests", new { name = "РўРµСЃС‚РѕРІС‹Р№ РіРѕСЃС‚СЊ" });
        Assert.Equal(HttpStatusCode.Created, guestResponse.StatusCode);
        var guest = await guestResponse.Content.ReadFromJsonAsync<GuestDto>();
        Assert.NotNull(guest);

        var request = new CreateBookingRequest(guest.Id, RoomId,
            DateOnly.FromDateTime(DateTime.Today).AddDays(0), DateOnly.FromDateTime(DateTime.Today).AddDays(2), null);
        var response = await client.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = await response.Content.ReadFromJsonAsync<BookingDto>();
        Assert.NotNull(booking);
        Assert.Equal(5000m, booking.TotalPrice);

        string path = $"/api/bookings/{booking.Id}";
        var service = new AddServiceRequest(BreakfastId, 2, DateTime.SpecifyKind(DateTime.Today.AddDays(1).AddHours(8), DateTimeKind.Unspecified));
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"{path}/services", service)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{path}/services", service)).StatusCode);

        using var reopened = factory.Reopen();
        using var secondClient = reopened.CreateClient();
        HotelApiFactory.AuthorizeAdmin(secondClient);
        var saved = await secondClient.GetFromJsonAsync<BookingDto>(path);
        Assert.Equal(booking.Id, saved!.Id);
        Assert.Equal(1000m, saved.ServicesTotal);
        Assert.Equal(6000m, saved.GrandTotal);
        var savedServices = await secondClient.GetFromJsonAsync<BookedServiceDto[]>($"{path}/services");
        Assert.Equal(2, Assert.Single(savedServices!).Quantity);
        Assert.Equal(HttpStatusCode.Conflict, (await secondClient.PostAsJsonAsync("/api/bookings", request)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await secondClient.PostAsync($"{path}/cancel", null)).StatusCode);
        Assert.Equal("Cancelled", (await secondClient.GetFromJsonAsync<BookingDto>(path))?.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await secondClient.PostAsync($"{path}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await secondClient.PostAsJsonAsync("/api/bookings", request)).StatusCode);
    }

    [Fact]
    public async Task TwoConcurrentBookingsYieldOneReservation()
    {
        using var factory = new HotelApiFactory();
        using var client = factory.CreateClient();
        var request = new CreateBookingRequest(await HotelApiFactory.RegisterAsync(client), RoomId,
            DateOnly.FromDateTime(DateTime.Today).AddDays(0), DateOnly.FromDateTime(DateTime.Today).AddDays(2), null);
        var other = request with { GuestId = await HotelApiFactory.RegisterAsync(client) };
        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/bookings", request),
            client.PostAsJsonAsync("/api/bookings", other));
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict },
            responses.Select(response => response.StatusCode).OrderBy(status => status).ToArray());
    }

    [Fact]
    public async Task CheckInAndCheckOutRequireExpectedStatusAndBlockedRoomRejectsBookings()
    {
        using var factory = new HotelApiFactory();
        using var client = factory.CreateClient();
        var request = new CreateBookingRequest(await HotelApiFactory.RegisterAsync(client), RoomId,
            DateOnly.FromDateTime(DateTime.Today).AddDays(0), DateOnly.FromDateTime(DateTime.Today).AddDays(2), null);
        string roomPath = $"/api/rooms/{RoomId}/availability";
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync(roomPath, new { available = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/bookings", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync(roomPath, new { available = true })).StatusCode);
        var response = await client.PostAsJsonAsync("/api/bookings", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        string path = response.Headers.Location!.ToString();

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{path}/check-out", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"{path}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{path}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"{path}/check-out", null)).StatusCode);
        Assert.Equal("CheckedOut", (await client.GetFromJsonAsync<BookingDto>(path))?.Status);
    }
}
