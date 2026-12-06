namespace HotelManagement.Booking;

public interface IBookingStore
{
    void Add(HotelBooking booking);

    HotelBooking? Find(Guid bookingId);
}
