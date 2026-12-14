using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using HotelManagement.Booking;
using HotelManagement.Contracts;
using HotelManagement.Guests;
using HotelManagement.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace HotelManagement.Api;

internal static class HotelAccess
{
    private const string Cookie = "hotel-guest";

    public static void UseHotelAccess(this WebApplication app)
    {
        string? password = app.Configuration["Hotel:AdminPassword"];
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            if (request.Path.StartsWithSegments("/guest-api") || request.Path.StartsWithSegments("/api")
                || request.Path.StartsWithSegments("/admin"))
            {
                context.Response.Headers.CacheControl = "no-store";
            }

            if (!HttpMethods.IsGet(request.Method) && request.Headers.Origin.Count > 0 &&
                request.Headers.Origin.ToString() != $"{request.Scheme}://{request.Host}")
            {
                context.Response.StatusCode = 403;
                return;
            }

            bool catalog = HttpMethods.IsGet(request.Method) &&
                (request.Path.StartsWithSegments("/api/rooms") || request.Path == "/api/services");
            bool admin = request.Path.StartsWithSegments("/admin") ||
                (request.Path.StartsWithSegments("/api") && !catalog);
            if (admin && context.Connection.LocalPort == LanAccess.Port)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (admin && !IsAdmin(request, password))
            {
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"Hotel administration\", charset=\"UTF-8\"";
                context.Response.StatusCode = 401;
                return;
            }

            await next();
        });
    }

    private static bool IsAdmin(HttpRequest request, string? password)
    {
        if (string.IsNullOrEmpty(password) ||
            !AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) ||
            !string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string expected = Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + password));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(header.Parameter ?? ""));
    }

    public static void MapGuestArea(this WebApplication app)
    {
        var protector = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Hotel.Guest.v1");
        var group = app.MapGroup("/guest-api");
        group.MapPost("/register", Register).RequireRateLimiting("accounts");
        group.MapPost("/login", Login).RequireRateLimiting("accounts");
        group.MapPost("/logout-all", (HttpContext context, HotelStore store) =>
        {
            if (GuestId(context, store) is not Guid guestId)
            {
                return Results.Unauthorized();
            }
            store.EndAllSessions(guestId);
            context.Response.Cookies.Delete(Cookie, Options(context));
            return Results.Ok(new { signedOut = true });
        });
        group.MapPost("/logout", (HttpContext context, HotelStore store) =>
        {
            if (TokenHash(context) is { } hash)
            {
                store.EndSession(hash);
            }
            context.Response.Cookies.Delete(Cookie, Options(context));
            return Results.Ok(new { signedOut = true });
        });
        group.MapGet("/me", (HttpContext context, HotelStore store) =>
        {
            var id = GuestId(context, store);
            var legacy = id is null ? LegacyGuest(context, store, protector) : null;
            return Results.Ok(new
            {
                guest = id is Guid guestId ? store.GetGuest(guestId) : null,
                legacy,
                adminAvailable = context.Connection.LocalPort != LanAccess.Port
            });
        });
        group.MapPut("/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, QuantityRequest request, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, store) ? store.ModifyService(id, item, request.Quantity) : Results.NotFound());
        group.MapDelete("/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, store) ? store.ModifyService(id, item, null) : Results.NotFound());
        group.MapGet("/bookings", (HttpContext context, HotelStore store) =>
            GuestId(context, store) is { } id ? Results.Ok(store.ListBookings(id).Select(b => b with { Comment = null })) : Results.Unauthorized());
        group.MapPost("/bookings", async (GuestBookingRequest request, HttpContext context, BookingService bookings,
            HotelStore store, CancellationToken token) =>
        {
            if (GuestId(context, store) is not { } id)
            {
                return Results.Unauthorized();
            }

            if (store.GetGuest(id) is null)
            {
                return Results.Unauthorized();
            }

            using var transaction = store.Begin();
            if (!store.LockRate(request.RoomId, request.RoomRevision))
            {
                return Results.Conflict(new { errorCode = "STALE_ROOM" });
            }
            var result = await bookings.CreateAsync(new CreateBookingRequest(id, request.RoomId,
                request.CheckInDate, request.CheckOutDate, null), token);
            if (!result.Success)
            {
                return HotelEndpoints.Error(result.ErrorCode!);
            }

            transaction.Commit();
            return Results.Json(store.Find(result.Booking!.Id)!.ToDto(), statusCode: 201);
        });
        group.MapPost("/bookings/{id:guid}/cancel", (Guid id, HttpContext context, HotelStore store) =>
        {
            if (!OwnsBooking(id, context, store))
            {
                return Results.NotFound();
            }

            var result = store.ChangeStatus(id, BookingStatuses.Created, BookingStatuses.Cancelled);
            return result.Booking is { } booking ? Results.Ok(booking with { Comment = null }) : HotelEndpoints.Error(result.Error!);
        });
        group.MapPost("/bookings/{id:guid}/services", (Guid id, AddServiceRequest request,
            HttpContext context, HotelStore store, BookingServiceCatalog services) =>
        {
            if (!OwnsBooking(id, context, store))
            {
                return Results.NotFound();
            }

            var result = services.Add(id, request);
            return result.Service is { } service ? Results.Ok(service) : HotelEndpoints.Error(result.Error!);
        });
        group.MapGet("/bookings/{id:guid}/services", (Guid id, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, store) ? Results.Ok(store.ListBookingServices(id)) : Results.NotFound());
    }

    private static bool OwnsBooking(Guid id, HttpContext context, HotelStore store) =>
        GuestId(context, store) is { } guest && store.Find(id)?.GuestId == guest;

    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword("", Guid.NewGuid().ToString());

    private static string? Email(string? value)
    {
        string? email = value?.Trim().ToLowerInvariant();
        return email is { Length: > 0 and <= 254 } &&
            System.Net.Mail.MailAddress.TryCreate(email, out var address) &&
            address.Address == email && address.Host.Contains('.') ? email : null;
    }

    private static IResult Register(AccountRequest request, HttpContext context, GuestService guests,
        HotelStore store, IDataProtectionProvider provider)
    {
        if (Email(request.Email) is not string email || string.IsNullOrWhiteSpace(request.Password)
            || request.Password.Length is < 8 or > 128)
        {
            return Results.BadRequest(new { errorCode = "INVALID_ACCOUNT" });
        }
        if (GuestId(context, store) is not null)
        {
            return Results.Conflict(new { errorCode = "ALREADY_SIGNED_IN" });
        }
        var legacy = LegacyGuest(context, store, provider.CreateProtector("Hotel.Guest.v1"));
        if (legacy?.Id != request.LegacyId)
        {
            return Results.Conflict(new { errorCode = "RELOAD_ACCOUNT" });
        }
        string passwordHash = Hasher.HashPassword(email, request.Password);
        using var transaction = store.Begin();
        var guest = legacy ?? guests.Register(request.Name);
        if (guest is null)
        {
            return Results.BadRequest(new { errorCode = "INVALID_ACCOUNT" });
        }
        if (!store.AddAccount(guest.Id, email, passwordHash))
        {
            return Results.Conflict(new { errorCode = "ACCOUNT_EXISTS" });
        }
        transaction.Commit();
        return SignIn(context, store, guest);
    }

    private static IResult Login(AccountRequest request, HttpContext context, HotelStore store)
    {
        if (Email(request.Email) is not string email || request.Password is not { Length: >= 8 and <= 128 })
        {
            return Results.Unauthorized();
        }
        var account = store.Account(email);
        var result = Hasher.VerifyHashedPassword(email, account?.PasswordHash ?? DummyHash, request.Password);
        if (result == PasswordVerificationResult.Failed || account is null)
        {
            return Results.Unauthorized();
        }
        return SignIn(context, store, store.GetGuest(account.Value.Id)!);
    }

    private static CookieOptions Options(HttpContext context) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = context.Request.IsHttps,
        Path = "/guest-api"
    };

    private static IResult SignIn(HttpContext context, HotelStore store, GuestDto guest)
    {
        if (TokenHash(context) is { } previous)
        {
            store.EndSession(previous);
        }
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        store.StartSession(guest.Id, Hash(token));
        context.Response.Cookies.Append(Cookie, token, Options(context));
        return Results.Ok(guest);
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string? TokenHash(HttpContext context) =>
        context.Request.Cookies[Cookie] is { Length: 64 } token ? Hash(token) : null;

    private static Guid? GuestId(HttpContext context, HotelStore store) =>
        TokenHash(context) is { } hash ? store.SessionGuest(hash) : null;

    private static GuestDto? LegacyGuest(HttpContext context, HotelStore store, IDataProtector protector)
    {
        if (context.Request.Cookies[Cookie] is not { Length: > 64 } value)
        {
            return null;
        }
        try
        {
            return Guid.TryParse(protector.Unprotect(value), out var id) && !store.HasAccount(id)
                ? store.GetGuest(id) : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

internal sealed record AccountRequest(string? Email, string? Password, string? Name, Guid? LegacyId);
internal sealed record GuestBookingRequest(Guid RoomId, DateOnly CheckInDate, DateOnly CheckOutDate, int? RoomRevision);
