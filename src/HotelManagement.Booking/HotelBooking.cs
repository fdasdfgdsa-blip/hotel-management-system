using HotelManagement.Contracts;

namespace HotelManagement.Booking;

public class HotelBooking
{
    public required Guid Id { get; init; }

    public required Guid GuestId { get; init; }

    public required Guid RoomId { get; init; }

    public DateOnly CheckInDate { get; init; }

    public DateOnly CheckOutDate { get; init; }

    public decimal TotalPrice { get; init; }

    public string? Comment { get; init; }

    public string Status { get; init; } = BookingStatuses.Created;

    public DateTime? CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public DateTime? ArrivedAt { get; init; }
    public DateTime? DepartedAt { get; init; }

    public string? RoomNumber { get; init; }
    public decimal ServicesTotal { get; init; }
    public BookingDto ToDto()
    {
        return new BookingDto(Id, GuestId, RoomId, CheckInDate, CheckOutDate, TotalPrice, Status, Comment, CreatedAt, UpdatedAt, ArrivedAt, DepartedAt, ServicesTotal, RoomNumber);
    }
}
