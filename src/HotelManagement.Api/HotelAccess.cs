using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using HotelManagement.Booking;
using HotelManagement.Contracts;
using HotelManagement.Guests;
using HotelManagement.Services;
using Microsoft.AspNetCore.DataProtection;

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
        group.MapPost("/register", (CreateGuestRequest request, HttpContext context, GuestService guests) =>
        {
            if (GuestId(context, protector) is { } existing && guests.Find(existing) is { } current)
            {
                return Results.Ok(current);
            }

            var guest = guests.Register(request.Name);
            if (guest is null)
            {
                return Results.BadRequest(new { errorCode = BookingErrorCodes.InvalidRequest });
            }

            context.Response.Cookies.Append(Cookie, protector.Protect(guest.Id.ToString()), new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = context.Request.IsHttps,
                MaxAge = TimeSpan.FromDays(30),
                Path = "/guest-api"
            });
            return Results.Ok(guest);
        });
        group.MapGet("/me", (HttpContext context, GuestService guests) =>
            Results.Ok(new { guest = GuestId(context, protector) is { } id ? guests.Find(id) : null }));
        group.MapPut("/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, QuantityRequest request, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, protector, store) ? store.ModifyService(id, item, request.Quantity) : Results.NotFound());
        group.MapDelete("/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, protector, store) ? store.ModifyService(id, item, null) : Results.NotFound());
        group.MapGet("/bookings", (HttpContext context, HotelStore store) =>
            GuestId(context, protector) is { } id ? Results.Ok(store.ListBookings(id).Select(b => b with { Comment = null })) : Results.Unauthorized());
        group.MapPost("/bookings", async (GuestBookingRequest request, HttpContext context, BookingService bookings,
            HotelStore store, CancellationToken token) =>
        {
            if (GuestId(context, protector) is not { } id)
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
            if (!OwnsBooking(id, context, protector, store))
            {
                return Results.NotFound();
            }

            var result = store.ChangeStatus(id, BookingStatuses.Created, BookingStatuses.Cancelled);
            return result.Booking is { } booking ? Results.Ok(booking with { Comment = null }) : HotelEndpoints.Error(result.Error!);
        });
        group.MapPost("/bookings/{id:guid}/services", (Guid id, AddServiceRequest request,
            HttpContext context, HotelStore store, BookingServiceCatalog services) =>
        {
            if (!OwnsBooking(id, context, protector, store))
            {
                return Results.NotFound();
            }

            var result = services.Add(id, request);
            return result.Service is { } service ? Results.Ok(service) : HotelEndpoints.Error(result.Error!);
        });
        group.MapGet("/bookings/{id:guid}/services", (Guid id, HttpContext context, HotelStore store) =>
            OwnsBooking(id, context, protector, store) ? Results.Ok(store.ListBookingServices(id)) : Results.NotFound());
    }

    private static bool OwnsBooking(Guid id, HttpContext context, IDataProtector protector, HotelStore store) =>
        GuestId(context, protector) is { } guest && store.Find(id)?.GuestId == guest;

    private static Guid? GuestId(HttpContext context, IDataProtector protector)
    {
        if (!context.Request.Cookies.TryGetValue(Cookie, out string? value))
        {
            return null;
        }

        try
        {
            return Guid.TryParse(protector.Unprotect(value), out var id) ? id : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

internal sealed record GuestBookingRequest(Guid RoomId, DateOnly CheckInDate, DateOnly CheckOutDate, int? RoomRevision = null);
