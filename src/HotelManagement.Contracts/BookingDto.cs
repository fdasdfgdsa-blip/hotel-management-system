namespace HotelManagement.Contracts;

public record BookingDto(
    Guid Id,
    Guid GuestId,
    Guid RoomId,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal TotalPrice,
    string Status, string? Comment = null, DateTime? CreatedAt = null, DateTime? UpdatedAt = null,
    DateTime? ArrivedAt = null, DateTime? DepartedAt = null, decimal ServicesTotal = 0, string? RoomNumber = null)
{
    public decimal GrandTotal => TotalPrice + ServicesTotal;
}
