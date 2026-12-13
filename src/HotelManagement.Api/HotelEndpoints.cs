using HotelManagement.Booking;
using HotelManagement.Contracts;
using HotelManagement.Guests;
using HotelManagement.Services;

namespace HotelManagement.Api;

internal static class HotelEndpoints
{
    public static void MapHotelEndpoints(this WebApplication app)
    {
        app.MapGet("/api/bookings/{id:guid}/history", (Guid id, HotelStore store) => store.History(id));
        app.MapGet("/api/rooms/{id:guid}", async (
            Guid id, IRoomCatalogService catalog, CancellationToken cancellationToken) =>
        {
            var room = await catalog.GetByIdAsync(id, cancellationToken);
            return room is null ? Error(RoomErrorCodes.RoomNotFound) : Results.Ok(room);
        });

        app.MapGet("/api/rooms/{id:guid}/availability", async (
            Guid id, DateOnly checkInDate, DateOnly checkOutDate, IRoomCatalogService catalog,
            HotelStore store, CancellationToken cancellationToken) =>
        {
            if (checkInDate < DateOnly.FromDateTime(DateTime.Today) || checkOutDate <= checkInDate)
            {
                return Error(RoomErrorCodes.InvalidBookingPeriod);
            }

            return await catalog.GetByIdAsync(id, cancellationToken) is null
                ? Error(RoomErrorCodes.RoomNotFound)
                : Results.Ok(new { available = store.IsAvailable(id, checkInDate, checkOutDate) });
        });

        app.MapPut("/api/rooms/{id:guid}/availability", async (
            Guid id, SetRoomAvailabilityRequest request, IRoomCatalogService catalog,
            HotelStore store, CancellationToken cancellationToken) =>
        {
            if (request.Available is not { } available)
            {
                return Error(BookingErrorCodes.InvalidRequest);
            }

            if (await catalog.GetByIdAsync(id, cancellationToken) is null)
            {
                return Error(RoomErrorCodes.RoomNotFound);
            }

            store.SetRoomBlocked(id, !available);
            return Results.NoContent();
        });

        app.MapGet("/api/bookings", (Guid? guestId, HotelStore store) => Results.Ok(store.ListBookings(guestId)));
        app.MapPost("/api/bookings/{id:guid}/cancel", (Guid id, HotelStore store) =>
            ChangeStatus(store, id, BookingStatuses.Created, BookingStatuses.Cancelled));
        app.MapPost("/api/bookings/{id:guid}/check-in", (Guid id, HotelStore store) =>
            ChangeStatus(store, id, BookingStatuses.Created, BookingStatuses.CheckedIn));
        app.MapPost("/api/bookings/{id:guid}/check-out", (Guid id, HotelStore store) =>
            ChangeStatus(store, id, BookingStatuses.CheckedIn, BookingStatuses.CheckedOut));

        app.MapPost("/api/guests", (CreateGuestRequest request, GuestService guests) =>
        {
            var guest = guests.Register(request.Name);
            return guest is null
                ? Error(BookingErrorCodes.InvalidRequest)
                : Results.Created($"/api/guests/{guest.Id}", guest);
        });

        app.MapGet("/api/guests", (GuestService guests) => Results.Ok(guests.GetAll()));

        app.MapGet("/api/guests/{id:guid}", (Guid id, GuestService guests) =>
            guests.Find(id) is { } guest ? Results.Ok(guest) : Error("GUEST_NOT_FOUND"));

        app.MapPut("/api/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, QuantityRequest request, HttpContext context, HotelStore store) =>
            store.ModifyService(id, item, request.Quantity));
        app.MapDelete("/api/bookings/{id:guid}/services/{item:guid}", (Guid id, Guid item, HttpContext context, HotelStore store) =>
            store.ModifyService(id, item, null));
        app.MapGet("/api/services", (BookingServiceCatalog services) => Results.Ok(services.GetCatalog()));
        app.MapGet("/api/bookings/{id:guid}/services", (Guid id, HotelStore store, BookingServiceCatalog services) =>
            store.Find(id) is null ? Error(BookingErrorCodes.BookingNotFound) : Results.Ok(services.GetForBooking(id)));
        app.MapPost("/api/bookings/{id:guid}/services", (Guid id, AddServiceRequest request, BookingServiceCatalog services) =>
        {
            var result = services.Add(id, request);
            return result.Service is { } service
                ? Results.Created($"/api/bookings/{id}/services", service)
                : Error(result.Error!);
        });
    }

    private static IResult ChangeStatus(HotelStore store, Guid id, string expected, string next)
    {
        var result = store.ChangeStatus(id, expected, next);
        return result.Booking is { } booking ? Results.Ok(booking) : Error(result.Error!);
    }

    internal static IResult Error(string code)
    {
        var body = new { errorCode = code };
        return code switch
        {
            BookingErrorCodes.BookingNotFound or RoomErrorCodes.RoomNotFound or "GUEST_NOT_FOUND"
                or ServiceErrorCodes.ServiceNotFound => Results.NotFound(body),
            "ROOM_BLOCKED" or RoomErrorCodes.RoomNotAvailable or BookingErrorCodes.InvalidStatus or ServiceErrorCodes.ServiceAlreadyAdded => Results.Conflict(body),
            _ => Results.BadRequest(body)
        };
    }
}

internal sealed record CreateGuestRequest(string? Name);

internal sealed record SetRoomAvailabilityRequest(bool? Available);

internal sealed record QuantityRequest(int Quantity);
