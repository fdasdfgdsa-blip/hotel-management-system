namespace HotelManagement.Contracts;

public sealed record GuestDto(Guid Id, string? Name);

public interface IGuestStore
{
    GuestDto CreateGuest(string name);

    GuestDto? GetGuest(Guid id);
}
