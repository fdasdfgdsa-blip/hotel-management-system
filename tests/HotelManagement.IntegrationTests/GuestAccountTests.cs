using System.Net;
using System.Net.Http.Json;
using HotelManagement.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace HotelManagement.IntegrationTests;

public sealed class GuestAccountTests : IDisposable
{
    private readonly HotelApiFactory factory = new();
    private const string Register = "/guest-api/register";
    private const string Login = "/guest-api/login";
    private const string Bookings = "/guest-api/bookings";
    private static readonly object Account = new { name = "Анна", email = "Anna@example.org", password = "test-password-14" };

    public void Dispose() => factory.Dispose();

    [Fact]
    public async Task LoginFromSecondBrowserRestoresBookingAfterRestart()
    {
        using var first = factory.CreateClient();
        first.DefaultRequestHeaders.Authorization = null;
        (await first.PostAsJsonAsync(Register, Account)).EnsureSuccessStatusCode();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var booking = await first.PostAsJsonAsync(Bookings, new
        {
            roomId = Guid.Parse("11111111-1111-1111-1111-111111111101"),
            checkInDate = today,
            checkOutDate = today.AddDays(2)
        });
        booking.EnsureSuccessStatusCode();
        using var reopened = factory.Reopen();
        using var second = reopened.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Bookings)).StatusCode);
        (await second.PostAsJsonAsync(Login, new { email = "anna@example.org", password = "test-password-14" })).EnsureSuccessStatusCode();
        var saved = Assert.Single((await second.GetFromJsonAsync<BookingDto[]>(Bookings))!);
        Assert.Equal((await booking.Content.ReadFromJsonAsync<BookingDto>())!.Id, saved.Id);
        (await first.PostAsync("/guest-api/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync(Bookings)).StatusCode);
        Assert.Single((await second.GetFromJsonAsync<BookingDto[]>(Bookings))!);
    }

    [Fact]
    public async Task LogoutInvalidatesServerSession()
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(Register, Account);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        (await client.PostAsync("/guest-api/logout", null)).EnsureSuccessStatusCode();
        using var second = factory.CreateClient();
        second.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Bookings)).StatusCode);
    }

    [Fact]
    public async Task DuplicateEmailRollsBackNewGuest()
    {
        using var client = factory.CreateClient();
        using var second = factory.CreateClient();
        (await client.PostAsJsonAsync(Register, Account)).EnsureSuccessStatusCode();
        var duplicate = await second.PostAsJsonAsync(Register, new { name = "Борис", email = "ANNA@example.org", password = "other-password" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Single((await client.GetFromJsonAsync<GuestDto[]>("/api/guests"))!);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Bookings)).StatusCode);
    }

    [Fact]
    public async Task BadPasswordAndInvalidRegistrationDoNotGrantAccess()
    {
        using var client = factory.CreateClient();
        using var other = factory.CreateClient();
        (await client.PostAsJsonAsync(Register, Account)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync(Register, new { name = "Анна" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync(Register, new { name = "Анна", email = "x@y.ru", password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.PostAsJsonAsync(Login, new { email = "anna@example.org", password = "wrong-password" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync(Bookings)).StatusCode);
    }

    [Fact]
    public async Task OnlyLegacyBrowserCanLinkExistingGuestOnce()
    {
        using var client = factory.CreateClient();
        var id = await HotelApiFactory.RegisterAsync(client);
        var link = new { legacyId = id, email = "guest@example.org", password = "test-password-14" };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Register, link)).StatusCode);
        var protector = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Hotel.Guest.v1");
        var cookie = "hotel-guest=" + protector.Protect(id.ToString());
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        var response = await client.PostAsJsonAsync(Register, link);
        response.EnsureSuccessStatusCode();
        Assert.Equal(id, (await response.Content.ReadFromJsonAsync<GuestDto>())!.Id);
        using var second = factory.CreateClient();
        second.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Bookings)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await second.PostAsJsonAsync(Register, link)).StatusCode);
    }

    [Fact]
    public async Task LogoutEverywhereRevokesBothSessions()
    {
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        (await first.PostAsJsonAsync(Register, Account)).EnsureSuccessStatusCode();
        (await second.PostAsJsonAsync(Login, Account)).EnsureSuccessStatusCode();
        (await second.PostAsync("/guest-api/logout-all", null)).EnsureSuccessStatusCode();
        foreach (var browser in new[] { first, second })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync(Bookings)).StatusCode);
        }
    }

    [Fact]
    public async Task AccountDataIsNotCachedAndCrossOriginChangesAreDenied()
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(Register, Account);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("password", await response.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Add("Origin", "https://other.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/guest-api/logout-all", null)).StatusCode);
    }

    [Fact]
    public async Task ExpiredSessionRequiresNewLogin()
    {
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync(Register, Account)).EnsureSuccessStatusCode();
        factory.Execute("UPDATE guest_sessions SET expires_at=now() - interval '1 minute'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Bookings)).StatusCode);
        (await client.PostAsJsonAsync(Login, Account)).EnsureSuccessStatusCode();
        (await client.GetAsync(Bookings)).EnsureSuccessStatusCode();
    }
}
