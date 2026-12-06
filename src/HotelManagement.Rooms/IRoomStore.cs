namespace HotelManagement.Rooms;

public interface IRoomStore
{
    IReadOnlyList<Room> GetAll();

    Room? Find(Guid roomId);

    bool IsFree(Guid roomId, DateOnly date);

    bool TryAddReservation(RoomReservation reservation);
}
