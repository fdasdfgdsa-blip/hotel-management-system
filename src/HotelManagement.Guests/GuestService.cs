using HotelManagement.Contracts;

namespace HotelManagement.Guests;

public sealed class GuestService(IGuestStore store)
{
    public GuestDto? Register(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return null;
        }

        return store.CreateGuest(name.Trim());
    }

    public IReadOnlyList<GuestDto> GetAll() => store.ListGuests();

    public GuestDto? Find(Guid id) => store.GetGuest(id);
}
