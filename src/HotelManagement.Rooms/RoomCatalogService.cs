using HotelManagement.Contracts;

namespace HotelManagement.Rooms;

public class RoomCatalogService : IRoomCatalogService
{
    private readonly IRoomStore _store;

    public RoomCatalogService(IRoomStore store)
    {
        _store = store;
    }

    public Task<IReadOnlyList<RoomDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        IReadOnlyList<RoomDto> rooms = _store.GetAll()
            .OrderBy(room => room.Floor)
            .ThenBy(room => room.Number, StringComparer.Ordinal)
            .Select(room => ToDto(room, today))
            .ToList();

        return Task.FromResult(rooms);
    }

    public Task<RoomDto?> GetByIdAsync(Guid roomId, CancellationToken cancellationToken)
    {
        var room = _store.Find(roomId);
        var today = DateOnly.FromDateTime(DateTime.Today);

        return Task.FromResult(room is null ? null : ToDto(room, today));
    }

    private RoomDto ToDto(Room room, DateOnly today)
    {
        return new RoomDto(
            room.Id,
            room.Number,
            room.CategoryName,
            room.Floor,
            room.PricePerNight,
            room.Capacity,
            _store.IsFree(room.Id, today),
            room.Revision);
    }
}
