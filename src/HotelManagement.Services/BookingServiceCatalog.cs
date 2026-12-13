using HotelManagement.Contracts;

namespace HotelManagement.Services;

public sealed class BookingServiceCatalog(IBookingServiceStore store)
{
    public IReadOnlyList<CatalogServiceDto> GetCatalog() => store.ListServices();

    public IReadOnlyList<BookedServiceDto> GetForBooking(Guid id) => store.ListBookingServices(id);

    public (BookedServiceDto? Service, string? Error) Add(Guid id, AddServiceRequest request)
    {
        if (request.Quantity is <= 0 or > AddServiceRequest.MaxQuantity)
        {
            return (null, ServiceErrorCodes.InvalidQuantity);
        }

        if (request.ServiceDate == default)
        {
            return (null, ServiceErrorCodes.InvalidServiceDate);
        }

        return store.AddService(id, request);
    }
}
