namespace HotelManagement.Contracts;

public sealed record CatalogServiceDto(Guid Id, string Name, decimal Price);

public sealed record AddServiceRequest(Guid ServiceId, int Quantity, DateTime ServiceDate)
{
    public const int MaxQuantity = 100;
}

public sealed record BookedServiceDto(Guid Id, Guid BookingId, Guid ServiceId, string Name, decimal Price,
    int Quantity, DateTime ServiceDate, string Status);

public interface IBookingServiceStore
{
    IReadOnlyList<CatalogServiceDto> ListServices();

    IReadOnlyList<BookedServiceDto> ListBookingServices(Guid bookingId);

    (BookedServiceDto? Service, string? Error) AddService(Guid bookingId, AddServiceRequest request);
}

public static class ServiceErrorCodes
{
    public const string InvalidQuantity = "INVALID_QUANTITY";
    public const string InvalidServiceDate = "INVALID_SERVICE_DATE";
    public const string ServiceNotFound = "SERVICE_NOT_FOUND";
    public const string ServiceAlreadyAdded = "SERVICE_ALREADY_ADDED";
}
