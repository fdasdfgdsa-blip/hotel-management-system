using HotelManagement.Booking;
using HotelManagement.Contracts;
using HotelManagement.Rooms;
using Npgsql;
using NpgsqlTypes;

namespace HotelManagement.Api;

internal sealed partial class HotelStore : IBookingStore, IRoomStore, IGuestStore, IBookingServiceStore, IDisposable
{
    private readonly NpgsqlConnection _connection;
    private NpgsqlTransaction? _transaction;

    public HotelStore(string connectionString)
    {
        _connection = new NpgsqlConnection(connectionString);
        _connection.Open();
    }

    public void Initialize(IEnumerable<Room> rooms)
    {
        using var transaction = Begin();
        Execute("SELECT pg_advisory_xact_lock(72689231)");
        using var schema = typeof(HotelStore).Assembly
            .GetManifestResourceStream("HotelManagement.Api.Database.schema.sql")
            ?? throw new InvalidOperationException("The PostgreSQL schema was not embedded.");
        using var reader = new StreamReader(schema);
        Execute(reader.ReadToEnd());

        foreach (var room in rooms)
        {
            Execute("""
                INSERT INTO rooms VALUES (@id, @number, @category, @floor, @price, @capacity)
                ON CONFLICT(id) DO NOTHING
                """, ("@id", room.Id), ("@number", room.Number), ("@category", room.CategoryName),
                ("@floor", room.Floor), ("@price", room.PricePerNight), ("@capacity", room.Capacity));
        }

        Execute("INSERT INTO categories SELECT DISTINCT category FROM rooms ON CONFLICT DO NOTHING");
        Execute("""
            INSERT INTO services VALUES
              ('33333333-3333-3333-3333-333333333301', 'Завтрак', '500'),
              ('33333333-3333-3333-3333-333333333302', 'Трансфер', '1500')
            ON CONFLICT(id) DO NOTHING
            """);
        transaction.Commit();
    }

    public NpgsqlTransaction Begin()
    {
        _transaction = _connection.BeginTransaction(System.Data.IsolationLevel.ReadCommitted);
        return _transaction;
    }

    IReadOnlyList<Room> IRoomStore.GetAll() =>
        Query("SELECT id, number, category, floor, price, capacity, revision FROM rooms WHERE NOT archived", ReadRoom);

    Room? IRoomStore.Find(Guid id) =>
        Query("SELECT id, number, category, floor, price, capacity, revision FROM rooms WHERE id = @id AND NOT archived",
            ReadRoom, ("@id", id)).SingleOrDefault();

    public bool LockRate(Guid roomId, int? revision)
    {
        LockRoom(roomId);
        return revision is null || ((IRoomStore)this).Find(roomId)?.Revision == revision;
    }

    public bool IsFree(Guid roomId, DateOnly date) =>
        Query("""
            SELECT 1 FROM reservations
            WHERE room_id = @id AND arrival <= @date AND @date < departure
            UNION ALL SELECT 1 FROM bookings WHERE room_id=@id AND status='CheckedIn' AND departure<=@today
            UNION ALL SELECT 1 FROM blocked_rooms WHERE room_id = @id LIMIT 1
            """, row => row.GetInt32(0), ("@today", DateOnly.FromDateTime(DateTime.Today)), ("@id", roomId), ("@date", date)).Count == 0;

    public bool TryAddReservation(RoomReservation reservation)
    {
        LockRoom(reservation.RoomId);
        return Execute("""
            INSERT INTO reservations (booking_id, room_id, arrival, departure)
            SELECT @booking, @room, @arrival, @departure
            WHERE EXISTS (SELECT FROM rooms WHERE id=@room AND NOT archived)
              AND NOT EXISTS (SELECT 1 FROM bookings WHERE room_id=@room AND status='CheckedIn' AND departure<=@today)
              AND NOT EXISTS (SELECT 1 FROM blocked_rooms WHERE room_id = @room)
              AND NOT EXISTS (
                SELECT 1 FROM reservations
                WHERE room_id = @room AND arrival < @departure AND @arrival < departure
            )
            """, ("@booking", reservation.BookingId), ("@today", DateOnly.FromDateTime(DateTime.Today)), ("@room", reservation.RoomId),
            ("@arrival", reservation.CheckInDate), ("@departure", reservation.CheckOutDate)) == 1;
    }

    private void LockRoom(Guid id) =>
        Execute("SELECT id FROM rooms WHERE id = @id FOR UPDATE", ("@id", id));

    private void LockBooking(Guid id) =>
        Execute("SELECT id FROM bookings WHERE id = @id FOR UPDATE", ("@id", id));

    public void Add(HotelBooking booking)
    {
        Execute("""
            INSERT INTO bookings (id,guest_id,room_id,arrival,departure,total,comment,status,room_number)
            SELECT @id, @guest, @room, @arrival, @departure, @total, @comment, @status, number FROM rooms WHERE id=@room
            """, ("@id", booking.Id), ("@guest", booking.GuestId), ("@room", booking.RoomId),
            ("@arrival", booking.CheckInDate), ("@departure", booking.CheckOutDate), ("@total", booking.TotalPrice),
            ("@comment", booking.Comment), ("@status", booking.Status));
        Execute("INSERT INTO booking_history(booking_id,status) VALUES (@id,'Created')", ("@id", booking.Id));
    }

    public object History(Guid id) => Query(
        "SELECT status, changed_at FROM booking_history WHERE booking_id=@id ORDER BY changed_at",
        row => new { status = row.GetString(0), at = row.GetDateTime(1) }, ("@id", id));

    public HotelBooking? Find(Guid id) =>
        Query(BookingSelect + " WHERE id = @id", ReadBooking, ("@id", id)).SingleOrDefault();

    private const string BookingSelect =
        "SELECT id, guest_id, room_id, arrival, departure, total, comment, status, created_at, updated_at, arrived_at, departed_at, (SELECT COALESCE(sum(price*quantity),0) FROM billable_services WHERE booking_id=bookings.id), room_number FROM bookings";

    private static Room ReadRoom(NpgsqlDataReader row) => new()
    {
        Id = row.GetGuid(0),
        Number = row.GetString(1),
        CategoryName = row.GetString(2),
        Floor = row.GetInt32(3),
        PricePerNight = row.GetDecimal(4),
        Capacity = row.GetInt32(5),
        Revision = row.GetInt32(6)
    };

    private static HotelBooking ReadBooking(NpgsqlDataReader row) => new()
    {
        Id = row.GetGuid(0),
        GuestId = row.GetGuid(1),
        RoomId = row.GetGuid(2),
        CheckInDate = row.GetFieldValue<DateOnly>(3),
        CheckOutDate = row.GetFieldValue<DateOnly>(4),
        TotalPrice = row.GetDecimal(5),
        Comment = row.IsDBNull(6) ? null : row.GetString(6),
        Status = row.GetString(7),
        CreatedAt = row.IsDBNull(8) ? null : row.GetDateTime(8),
        UpdatedAt = row.IsDBNull(9) ? null : row.GetDateTime(9),
        ArrivedAt = row.IsDBNull(10) ? null : row.GetDateTime(10),
        ServicesTotal = row.GetDecimal(12),
        RoomNumber = row.IsDBNull(13) ? null : row.GetString(13),
        DepartedAt = row.IsDBNull(11) ? null : row.GetDateTime(11)
    };

    private int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        return command.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> read,
        params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        using var reader = command.ExecuteReader();
        var result = new List<T>();
        while (reader.Read())
        {
            result.Add(read(reader));
        }

        return result;
    }

    private NpgsqlCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        var command = _connection.CreateCommand();
        command.Transaction = _transaction?.Connection is null ? null : _transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            if (value is null)
            {
                command.Parameters.AddWithValue(name, NpgsqlDbType.Text, DBNull.Value);
            }
            else
            {
                command.Parameters.AddWithValue(name, value);
            }
        }

        return command;
    }

    public void Dispose() => _connection.Dispose();
}
