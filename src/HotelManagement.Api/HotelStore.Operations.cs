using HotelManagement.Booking;
using HotelManagement.Contracts;

namespace HotelManagement.Api;

internal sealed partial class HotelStore
{
    public bool IsAvailable(Guid id, DateOnly arrival, DateOnly departure) =>
        Query("""
            SELECT 1 FROM reservations
            WHERE room_id = @id AND arrival < @departure AND @arrival < departure
            UNION ALL SELECT 1 FROM bookings WHERE room_id=@id AND status='CheckedIn' AND departure<=@today
            UNION ALL SELECT 1 FROM blocked_rooms WHERE room_id = @id LIMIT 1
            """, row => row.GetInt32(0), ("@today", DateOnly.FromDateTime(DateTime.Today)), ("@id", id), ("@arrival", arrival), ("@departure", departure)).Count == 0;

    public void SetRoomBlocked(Guid id, bool blocked)
    {
        using var transaction = Begin();
        LockRoom(id);
        if (blocked)
        {
            Execute("INSERT INTO blocked_rooms VALUES (@id) ON CONFLICT DO NOTHING", ("@id", id));
        }
        else
        {
            Execute("DELETE FROM blocked_rooms WHERE room_id = @id", ("@id", id));
        }

        transaction.Commit();
    }

    public IReadOnlyList<BookingDto> ListBookings(Guid? guestId) =>
        Query(BookingSelect + " WHERE CAST(@guest AS uuid) IS NULL OR guest_id = CAST(@guest AS uuid) ORDER BY arrival, id",
            row => ReadBooking(row).ToDto(), ("@guest", guestId));

    public (BookingDto? Booking, string? Error) ChangeStatus(Guid id, string expected, string next)
    {
        using var transaction = Begin();
        LockBooking(id);
        var booking = Find(id);
        if (booking is null)
        {
            return (null, BookingErrorCodes.BookingNotFound);
        }

        if (booking.Status != expected)
        {
            return (null, BookingErrorCodes.InvalidStatus);
        }

        LockRoom(booking.RoomId);
        if (next == BookingStatuses.CheckedIn)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (today < booking.CheckInDate || today >= booking.CheckOutDate)
            {
                return (null, BookingErrorCodes.InvalidStatus);
            }

            if (Query("SELECT 1 FROM blocked_rooms WHERE room_id=@room", row => 1, ("@room", booking.RoomId)).Count > 0)
            {
                return (null, "ROOM_BLOCKED");
            }

            if (Query("SELECT 1 FROM bookings WHERE room_id=@room AND status='CheckedIn'",
                row => 1, ("@room", booking.RoomId)).Count > 0)
            {
                return (null, "ROOM_NOT_AVAILABLE");
            }
        }
        Execute("""
            UPDATE bookings SET status=@status, updated_at=clock_timestamp(),
              arrived_at=CASE WHEN @status='CheckedIn' THEN now() ELSE arrived_at END,
              departed_at=CASE WHEN @status='CheckedOut' THEN clock_timestamp() ELSE departed_at END
            WHERE id=@id
            """, ("@status", next), ("@id", id));
        Execute("INSERT INTO booking_history(booking_id,status) VALUES (@id,@status)", ("@id", id), ("@status", next));
        if (next is BookingStatuses.Cancelled or BookingStatuses.CheckedOut)
        {
            Execute("DELETE FROM reservations WHERE booking_id = @id", ("@id", id));
        }

        var result = Find(id)!.ToDto();
        transaction.Commit();
        return (result, null);
    }

    public GuestDto CreateGuest(string name)
    {
        var guest = new GuestDto(Guid.NewGuid(), name.Trim());
        Execute("INSERT INTO guests VALUES (@id, @name)", ("@id", guest.Id), ("@name", guest.Name));
        return guest;
    }

    public IReadOnlyList<GuestDto> ListGuests() =>
        Query("SELECT id, name FROM guests ORDER BY name NULLS LAST, id", ReadGuest);

    public GuestDto? GetGuest(Guid id) =>
        Query("SELECT id, name FROM guests WHERE id = @id", ReadGuest, ("@id", id)).SingleOrDefault();

    private static GuestDto ReadGuest(Npgsql.NpgsqlDataReader row) =>
        new(row.GetGuid(0), row.IsDBNull(1) ? null : row.GetString(1));

    public IReadOnlyList<CatalogServiceDto> ListServices() =>
        Query("SELECT id, name, price FROM services ORDER BY name",
            row => new CatalogServiceDto(row.GetGuid(0), row.GetString(1), row.GetDecimal(2)));

    public (BookedServiceDto? Service, string? Error) AddService(Guid bookingId, AddServiceRequest request)
    {
        using var transaction = Begin();
        LockBooking(bookingId);
        var booking = Find(bookingId);
        if (booking is null)
        {
            return (null, BookingErrorCodes.BookingNotFound);
        }

        if (booking.Status is BookingStatuses.Cancelled or BookingStatuses.CheckedOut)
        {
            return (null, BookingErrorCodes.InvalidStatus);
        }

        var date = DateOnly.FromDateTime(request.ServiceDate);
        if (request.ServiceDate.Kind != DateTimeKind.Unspecified || request.ServiceDate <= DateTime.Now || date < booking.CheckInDate || date >= booking.CheckOutDate)
        {
            return (null, ServiceErrorCodes.InvalidServiceDate);
        }

        var service = ListServices().SingleOrDefault(item => item.Id == request.ServiceId);
        if (service is null)
        {
            return (null, ServiceErrorCodes.ServiceNotFound);
        }

        var item = new BookedServiceDto(Guid.NewGuid(), bookingId, service.Id, service.Name, service.Price,
            request.Quantity, request.ServiceDate, "Added");
        int inserted = Execute("""
            INSERT INTO booking_services VALUES (@id, @booking, @service, @quantity, @date, @price)
            ON CONFLICT DO NOTHING
            """, ("@id", item.Id), ("@booking", bookingId), ("@service", service.Id),
            ("@quantity", item.Quantity), ("@date", DateTime.SpecifyKind(item.ServiceDate, DateTimeKind.Unspecified)), ("@price", item.Price));
        if (inserted == 0)
        {
            return (null, ServiceErrorCodes.ServiceAlreadyAdded);
        }

        TouchBooking(bookingId);
        transaction.Commit();
        return (item, null);
    }

    private void TouchBooking(Guid id) =>
        Execute("UPDATE bookings SET updated_at=clock_timestamp() WHERE id=@id", ("@id", id));

    public IResult ModifyService(Guid id, Guid item, int? quantity)
    {
        if (quantity is <= 0 or > AddServiceRequest.MaxQuantity)
        {
            return HotelEndpoints.Error(ServiceErrorCodes.InvalidQuantity);
        }

        using var transaction = Begin();
        LockBooking(id);
        if (Find(id)?.Status is not (BookingStatuses.Created or BookingStatuses.CheckedIn))
        {
            return HotelEndpoints.Error(BookingErrorCodes.InvalidStatus);
        }

        string sql = quantity.HasValue ? "UPDATE booking_services SET quantity=@quantity" : "DELETE FROM booking_services";
        int count = Execute(sql + " WHERE booking_id=@id AND id=@item AND service_date>@now",
            ("@id", id), ("@item", item), ("@now", DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified)),
            ("@quantity", quantity ?? 0));
        if (count == 0)
        {
            return HotelEndpoints.Error(ServiceErrorCodes.InvalidServiceDate);
        }

        TouchBooking(id);
        transaction.Commit();
        return Results.Ok(new { success = true });
    }

    public IReadOnlyList<BookedServiceDto> ListBookingServices(Guid bookingId) =>
        Query("""
            SELECT bs.id, bs.booking_id, s.id, s.name, bs.price, bs.quantity, bs.service_date
            FROM billable_services bs JOIN services s ON s.id = bs.service_id
            WHERE bs.booking_id = @id ORDER BY bs.service_date, bs.id
            """, row => new BookedServiceDto(row.GetGuid(0), row.GetGuid(1), row.GetGuid(2), row.GetString(3),
                row.GetDecimal(4), row.GetInt32(5), row.GetDateTime(6), "Added"), ("@id", bookingId));
}
