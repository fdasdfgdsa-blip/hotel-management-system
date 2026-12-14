using HotelManagement.Contracts;

namespace HotelManagement.Api;

internal record RoomInput(string Number, string CategoryName, int Floor, decimal PricePerNight, int Capacity, int? Revision = null);
internal record CategoryInput(string Name);

internal static class Management
{
    internal static void MapManagement(this WebApplication app)
    {
        app.MapPut("/api/guests/{id:guid}", (Guid id, CreateGuestRequest input, HotelStore store) =>
            store.RenameGuest(id, input.Name));
        var group = app.MapGroup("/api/manage");
        group.MapGet("/rooms", (HotelStore store) => store.RoomStates());
        group.MapGet("/categories", (HotelStore store) => store.Categories());
        group.MapPost("/categories", (CategoryInput input, HotelStore store) => store.SaveCategory(null, input.Name));
        group.MapPut("/categories", (string current, CategoryInput input, HotelStore store) => store.SaveCategory(current, input.Name));
        group.MapPost("/rooms", (RoomInput room, HotelStore store) => store.SaveRoom(null, room));
        group.MapPut("/rooms/{id:guid}", (Guid id, RoomInput room, HotelStore store) => store.SaveRoom(id, room));
        group.MapPost("/rooms/{id:guid}/restore", (Guid id, HotelStore store) => store.RestoreRoom(id));
        group.MapDelete("/rooms/{id:guid}", (Guid id, HotelStore store) => store.ArchiveRoom(id));
    }
}

internal sealed partial class HotelStore
{
    public IResult RenameGuest(Guid id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return Results.BadRequest();
        }

        return Execute("UPDATE guests SET name=@name WHERE id=@id", ("@name", name.Trim()), ("@id", id)) == 1
            ? Results.NoContent() : Results.NotFound();
    }

    public object RoomStates() => Query("""
        SELECT id, number, archived, EXISTS(SELECT FROM blocked_rooms WHERE room_id=r.id),
            EXISTS(SELECT FROM bookings WHERE room_id=r.id AND status='CheckedIn'), category, floor, capacity, price
        FROM rooms r ORDER BY number
        """, row => new
    {
        id = row.GetGuid(0),
        number = row.GetString(1),
        archived = row.GetBoolean(2),
        blocked = row.GetBoolean(3),
        occupied = row.GetBoolean(4),
        category = row.GetString(5),
        floor = row.GetInt32(6),
        capacity = row.GetInt32(7),
        pricePerNight = row.GetDecimal(8)
    });

    public List<string> Categories() => Query("SELECT name FROM categories ORDER BY name", row => row.GetString(0));

    private void LockCatalog() => Execute("SELECT pg_advisory_xact_lock(72689231)");

    public IResult SaveCategory(string? current, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return Results.BadRequest();
        }

        using var tx = Begin();
        LockCatalog();
        name = name.Trim();
        if (Categories().Any(item => item != current && string.Equals(item, name, StringComparison.OrdinalIgnoreCase)))
        {
            return Results.Conflict(new { errorCode = "DUPLICATE_CATEGORY" });
        }

        if (current is null)
        {
            Execute("INSERT INTO categories VALUES (@name)", ("@name", name));
        }
        else
        {
            if (Execute("UPDATE categories SET name=@name WHERE name=@old", ("@name", name), ("@old", current)) == 0)
            {
                return Results.NotFound();
            }

            Execute("UPDATE rooms SET category=@name, revision=revision+1 WHERE category=@old", ("@name", name), ("@old", current));
        }
        tx.Commit();
        return Results.NoContent();
    }

    public IResult SaveRoom(Guid? existing, RoomInput room)
    {
        if (string.IsNullOrWhiteSpace(room.Number) || room.Number.Trim().Length > 20 ||
            room.Floor is < 1 or > 200 || room.Capacity is < 1 or > 100 ||
            room.PricePerNight is <= 0 or > 10000000 || decimal.Round(room.PricePerNight, 2) != room.PricePerNight)
        {
            return Results.BadRequest();
        }

        using var tx = Begin();
        LockCatalog();
        if (!Categories().Contains(room.CategoryName))
        {
            return Results.BadRequest();
        }

        var id = existing ?? Guid.NewGuid();
        string number = room.Number.Trim();
        if (Query("SELECT FROM rooms WHERE lower(number)=lower(@number) AND id<>@id", row => true,
            ("@number", number), ("@id", id)).Count > 0)
        {
            return Results.Conflict(new { errorCode = "DUPLICATE_ROOM" });
        }

        if (existing.HasValue)
        {
            LockRoom(id);
            var current = ((HotelManagement.Rooms.IRoomStore)this).Find(id);
            if (current is null)
            {
                return Results.NotFound();
            }

            if (current.Number != number && Query("SELECT 1 FROM reservations WHERE room_id=@id LIMIT 1",
                row => 1, ("@id", id)).Count > 0)
            {
                return Results.Conflict(new { errorCode = "ACTIVE_NUMBER" });
            }

            if (room.Revision != current.Revision)
            {
                return Results.Conflict(new { errorCode = "STALE_ROOM" });
            }
        }

        var sql = existing is null
            ? "INSERT INTO rooms(id,number,category,floor,price,capacity) VALUES (@id,@number,@category,@floor,@price,@capacity)"
            : "UPDATE rooms SET revision=revision+1,number=@number,category=@category,floor=@floor,price=@price,capacity=@capacity WHERE id=@id AND NOT archived";
        if (Execute(sql, ("@id", id), ("@number", number), ("@category", room.CategoryName),
            ("@floor", room.Floor), ("@price", room.PricePerNight), ("@capacity", room.Capacity)) == 0)
        {
            return Results.NotFound();
        }

        tx.Commit();
        return Results.Ok(new { id });
    }

    public IResult RestoreRoom(Guid id)
    {
        // Keep the original id, history and any maintenance block.
        return Execute("UPDATE rooms SET archived=false, revision=revision+1 WHERE id=@id AND archived",
            ("@id", id)) == 1 ? Results.NoContent() : Results.NotFound();
    }

    public IResult ArchiveRoom(Guid id)
    {
        using var tx = Begin();
        LockRoom(id);
        if (Query("SELECT FROM reservations WHERE room_id=@id", row => true, ("@id", id)).Count > 0)
        {
            return Results.Conflict(new { errorCode = "ACTIVE_BOOKING" });
        }

        if (Execute("UPDATE rooms SET archived=true, revision=revision+1 WHERE id=@id AND NOT archived", ("@id", id)) == 0)
        {
            return Results.NotFound();
        }

        tx.Commit();
        return Results.NoContent();
    }
}
