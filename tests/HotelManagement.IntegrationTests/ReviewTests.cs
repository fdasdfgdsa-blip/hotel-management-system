using System.Net;
using System.Net.Http.Json;
using HotelManagement.Contracts;

namespace HotelManagement.IntegrationTests;

public sealed class ReviewTests : IDisposable
{
    private readonly HotelApiFactory factory = new();
    private readonly HttpClient client;
    private static readonly Guid Room = Guid.Parse("11111111-1111-1111-1111-111111111101");
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    public ReviewTests() => client = factory.CreateClient();

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<HttpResponseMessage> Book(int offset = 0) =>
        await client.PostAsJsonAsync("/api/bookings", new CreateBookingRequest(
            await HotelApiFactory.RegisterAsync(client), Room, Today.AddDays(offset), Today.AddDays(offset + 2), "Тест"));

    [Fact]
    public async Task PastArrivalIsRejected() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Book(-1)).StatusCode);

    [Fact]
    public async Task UnknownGuestIsNotCreated()
    {
        var request = new CreateBookingRequest(Guid.NewGuid(), Room, Today, Today.AddDays(1), null);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/bookings", request)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<GuestDto[]>("/api/guests"))!);
    }

    [Fact]
    public async Task EarlyArrivalIsRejected()
    {
        var path = (await Book(1)).Headers.Location;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{path}/check-in", null)).StatusCode);
    }

    [Fact]
    public async Task OverdueStayPreventsSecondArrival()
    {
        var first = (await Book()).Headers.Location;
        var second = (await Book(2)).Headers.Location;
        (await client.PostAsync($"{first}/check-in", null)).EnsureSuccessStatusCode();
        factory.Execute("""
            UPDATE bookings SET arrival=arrival-2, departure=departure-2;
            UPDATE reservations SET arrival=arrival-2, departure=departure-2;
            """);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{second}/check-in", null)).StatusCode);
        (await client.PostAsync($"{first}/check-out", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"{second}/check-in", null)).EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<BookingDto>(first);
        Assert.NotNull(saved!.ArrivedAt);
        Assert.NotNull(saved.DepartedAt);
        Assert.Equal(3, (await client.GetFromJsonAsync<object[]>($"{first}/history"))!.Length);
    }

    [Fact]
    public async Task AnonymousAndInvalidCredentialsAreRejected()
    {
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/guests")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Basic", "YWJj");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/manage/rooms")).StatusCode);
    }

    [Fact]
    public async Task AnotherGuestCannotReadOrCancel()
    {
        var path = (await Book()).Headers.Location!.ToString().Replace("/api/", "/guest-api/");
        client.DefaultRequestHeaders.Authorization = null;
        (await client.PostAsJsonAsync("/guest-api/register", new { name = "Другой", email = "test@example.org", password = "test-guest" })).EnsureSuccessStatusCode();
        Assert.Empty((await client.GetFromJsonAsync<BookingDto[]>("/guest-api/bookings"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path + "/services")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path + "/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task CatalogValidationAndArchive()
    {
        const string url = "/api/manage/rooms";
        var room = new { number = "405", categoryName = "Люкс", floor = 4, capacity = 2, pricePerNight = 5000 };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, room with { capacity = 0 })).StatusCode);
        (await client.PostAsJsonAsync(url, room)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url, room)).StatusCode);
        var rooms = await client.GetFromJsonAsync<RoomDto[]>("/api/rooms");
        var id = rooms!.Single(r => r.Number == "405").Id;
        (await client.PutAsJsonAsync($"{url}/{id}", new { room.number, room.categoryName, floor = 5, room.capacity, room.pricePerNight, revision = 1 })).EnsureSuccessStatusCode();
        Assert.Equal(5, (await client.GetFromJsonAsync<RoomDto>($"/api/rooms/{id}"))!.Floor);
        (await client.DeleteAsync($"{url}/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/rooms/{id}")).StatusCode);
        await Book();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{url}/{Room}")).StatusCode);
    }

    [Fact]
    public async Task ArchiveAndRestorePreserveBlockAndPriorBooking()
    {
        var path = (await Book()).Headers.Location;
        (await client.PostAsync($"{path}/cancel", null)).EnsureSuccessStatusCode();
        string url = $"/api/manage/rooms/{Room}";
        (await client.PutAsJsonAsync($"/api/rooms/{Room}/availability", new { available = false })).EnsureSuccessStatusCode();
        (await client.DeleteAsync(url)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/rooms/{Room}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Book()).StatusCode);
        (await client.PostAsync($"{url}/restore", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{url}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Book()).StatusCode);
        Assert.Equal("101", (await client.GetFromJsonAsync<BookingDto>(path))!.RoomNumber);
        (await client.PutAsJsonAsync($"/api/rooms/{Room}/availability", new { available = true })).EnsureSuccessStatusCode();
        (await Book()).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task RestoreRequiresAdministrator()
    {
        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/manage/rooms/{Room}/restore", null)).StatusCode);
    }

    private async Task<string> BookWithBreakfast()
    {
        var path = (await Book()).Headers.Location!.ToString();
        var order = new AddServiceRequest(Guid.Parse("33333333-3333-3333-3333-333333333301"), 2,
            Today.AddDays(1).ToDateTime(new TimeOnly(9, 0)));
        (await client.PostAsJsonAsync($"{path}/services", order)).EnsureSuccessStatusCode();
        Assert.Equal(6000m, (await client.GetFromJsonAsync<BookingDto>(path))!.GrandTotal);
        return path;
    }

    [Fact]
    public async Task CancelledBookingExcludesServices()
    {
        var path = await BookWithBreakfast();
        (await client.PostAsync($"{path}/cancel", null)).EnsureSuccessStatusCode();
        var booking = await client.GetFromJsonAsync<BookingDto>(path);
        Assert.Equal(0m, booking!.ServicesTotal);
        Assert.Equal(5000m, booking.GrandTotal);
        Assert.Empty((await client.GetFromJsonAsync<BookedServiceDto[]>($"{path}/services"))!);
    }

    [Fact]
    public async Task EarlyCheckoutKeepsOnlyElapsedServices()
    {
        var path = await BookWithBreakfast();
        (await client.PostAsync($"{path}/check-in", null)).EnsureSuccessStatusCode();
        factory.Execute("""
            INSERT INTO booking_services
            SELECT gen_random_uuid(), booking_id, '33333333-3333-3333-3333-333333333302', 1,
                (now() AT TIME ZONE 'Europe/Moscow') - interval '1 minute', 1500
            FROM booking_services;
            """);
        (await client.PostAsync($"{path}/check-out", null)).EnsureSuccessStatusCode();
        var booking = await client.GetFromJsonAsync<BookingDto>(path);
        Assert.Equal(1500m, booking!.ServicesTotal);
        Assert.Equal(6500m, booking.GrandTotal);
        var items = await client.GetFromJsonAsync<BookedServiceDto[]>($"{path}/services");
        Assert.Equal(1500m, Assert.Single(items!).Price);
    }

    [Fact]
    public async Task ServicePricesAreFrozenAndOrdersCanChange()
    {
        var path = (await Book(1)).Headers.Location;
        var url = path + "/services";
        var order = new AddServiceRequest(Guid.Parse("33333333-3333-3333-3333-333333333301"), 1,
            Today.AddDays(1).ToDateTime(new TimeOnly(9, 0)));
        var added = await client.PostAsJsonAsync(url, order);
        var item = (await added.Content.ReadFromJsonAsync<BookedServiceDto>())!;
        factory.Execute("UPDATE services SET price=600");
        (await client.PostAsJsonAsync(url, order with { ServiceDate = order.ServiceDate.AddDays(1) })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"{url}/{item.Id}", new { quantity = 2 })).EnsureSuccessStatusCode();
        Assert.Equal(6600m, (await client.GetFromJsonAsync<BookingDto>(path))!.GrandTotal);
        (await client.DeleteAsync($"{url}/{item.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(5600m, (await client.GetFromJsonAsync<BookingDto>(path))!.GrandTotal);
    }

    private async Task<RoomDto> LoadRoom() =>
        (await client.GetFromJsonAsync<RoomDto>($"/api/rooms/{Room}"))!;

    [Fact]
    public async Task OutdatedEditorCannotOverwriteRate()
    {
        var old = await LoadRoom();
        var url = $"/api/manage/rooms/{Room}";
        (await client.PutAsJsonAsync(url, old with { PricePerNight = 3900 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, old with { Capacity = 4 })).StatusCode);
        Assert.Equal(3900m, (await LoadRoom()).PricePerNight);
    }

    [Fact]
    public async Task GuestMustAcceptUpdatedRate()
    {
        var old = await LoadRoom();
        (await client.PutAsJsonAsync($"/api/manage/rooms/{Room}", old with { PricePerNight = 3900 })).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = null;
        (await client.PostAsJsonAsync("/guest-api/register", new { name = "Анна", email = "test@example.org", password = "test-guest" })).EnsureSuccessStatusCode();
        const string url = "/guest-api/bookings";
        var request = new { roomId = Room, checkInDate = Today, checkOutDate = Today.AddDays(3), roomRevision = old.Revision };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url, request)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<BookingDto[]>(url))!);
        var accepted = await client.PostAsJsonAsync(url, request with { roomRevision = (await LoadRoom()).Revision });
        Assert.Equal(11700m, (await accepted.Content.ReadFromJsonAsync<BookingDto>())!.TotalPrice);
    }

    [Fact]
    public async Task ClosedRoomRequiresReopeningBeforeArrival()
    {
        var path = (await Book()).Headers.Location;
        var url = $"/api/rooms/{Room}/availability";
        (await client.PutAsJsonAsync(url, new { available = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{path}/check-in", null)).StatusCode);
        Assert.Null((await client.GetFromJsonAsync<BookingDto>(path))!.ArrivedAt);
        (await client.PutAsJsonAsync(url, new { available = true })).EnsureSuccessStatusCode();
        (await client.PostAsync($"{path}/check-in", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task RoomNumberSurvivesRenaming()
    {
        var path = (await Book()).Headers.Location;
        var url = $"/api/manage/rooms/{Room}";
        var renamed = (await LoadRoom()) with { Number = "909" };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, renamed)).StatusCode);
        (await client.PostAsync($"{path}/cancel", null)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url, renamed)).EnsureSuccessStatusCode();
        Assert.Equal("101", (await client.GetFromJsonAsync<BookingDto>(path))!.RoomNumber);
    }

    [Fact]
    public async Task ServiceQuantityIsBoundedForBothOperations()
    {
        var path = await BookWithBreakfast() + "/services";
        var item = Assert.Single((await client.GetFromJsonAsync<BookedServiceDto[]>(path))!);
        var order = new AddServiceRequest(item.ServiceId, 101, item.ServiceDate);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, order)).StatusCode);
        var url = $"{path}/{item.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { quantity = 999999 })).StatusCode);
        (await client.PutAsJsonAsync(url, new { quantity = 100 })).EnsureSuccessStatusCode();
        Assert.Equal(100, Assert.Single((await client.GetFromJsonAsync<BookedServiceDto[]>(path))!).Quantity);
    }

    [Fact]
    public async Task CategoryCasingCanChangeWithoutDuplicates()
    {
        const string url = "/api/manage/categories";
        (await client.PostAsJsonAsync(url, new { name = "Comfort" })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url + "?current=Comfort", new { name = "COMFORT" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url, new { name = "comfort" })).StatusCode);
    }
}
