using System.Threading.RateLimiting;
using HotelManagement.Api;
using HotelManagement.Booking;
using HotelManagement.Contracts;
using HotelManagement.Guests;
using HotelManagement.Rooms;
using HotelManagement.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;


var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("Hotel")))
{
    throw new InvalidOperationException("Задайте ConnectionStrings__Hotel для PostgreSQL.");
}

if (string.IsNullOrWhiteSpace(builder.Configuration["Hotel:AdminPassword"]) ||
    builder.Configuration["Hotel:AdminPassword"] == "replace_with_local_admin_password")
{
    throw new InvalidOperationException("Задайте пароль администратора Hotel__AdminPassword.");
}

string keyDirectory = builder.Configuration["Hotel:KeyDirectory"]
    ?? Path.Combine(builder.Environment.ContentRootPath, ".hotel-keys");
LanAccess.Configure(builder, keyDirectory);
builder.Services.AddDataProtection()
    .SetApplicationName("HotelManagement")
    .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
builder.Services.AddScoped(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    string connectionString = configuration.GetConnectionString("Hotel")
        ?? throw new InvalidOperationException("Set ConnectionStrings:Hotel to a PostgreSQL connection string.");
    return new HotelStore(connectionString);
});
builder.Services.AddScoped<IRoomStore>(provider => provider.GetRequiredService<HotelStore>());
builder.Services.AddScoped<IRoomCatalogService, RoomCatalogService>();
builder.Services.AddScoped<IRoomReservationService, RoomReservationService>();
builder.Services.AddScoped<IBookingStore>(provider => provider.GetRequiredService<HotelStore>());
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<IGuestStore>(provider => provider.GetRequiredService<HotelStore>());
builder.Services.AddScoped<IBookingServiceStore>(provider => provider.GetRequiredService<HotelStore>());
builder.Services.AddScoped<GuestService>();
builder.Services.AddScoped<BookingServiceCatalog>();

// Ошибки чтения тела запроса обрабатываются одинаково во всех окружениях.
// Исключения журналируются в обработчике ниже, поэтому стандартная запись
// ExceptionHandlerMiddleware отключена в appsettings.json.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<HotelStore>().Initialize(SeedData.Rooms);
}

app.UseRouting();
app.UseRateLimiter();
app.UseHotelAccess();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHotelEndpoints();
app.MapGuestArea();
app.MapManagement();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("HotelManagement.Api");

    if (exception is BadHttpRequestException badRequest)
    {
        logger.LogWarning(
            "Bad request {Method} {Path}",
            context.Request.Method,
            context.Request.Path);

        context.Response.StatusCode = badRequest.StatusCode;
        await context.Response.WriteAsJsonAsync(new { errorCode = BookingErrorCodes.InvalidRequest });
        return;
    }

    logger.LogError(exception, "Unhandled error {Method} {Path}", context.Request.Method, context.Request.Path);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { errorCode = ApiErrorCodes.InternalError });
}));

app.MapGet("/api/rooms", async (IRoomCatalogService catalog, CancellationToken cancellationToken) =>
    Results.Ok(await catalog.GetAllAsync(cancellationToken)));

app.MapPost("/api/bookings", async (
    CreateBookingRequest request,
    BookingService bookings,
    HotelStore store,
    CancellationToken cancellationToken) =>
{
    if (request.GuestId == Guid.Empty || request.Comment?.Length > 500)
    {
        return HotelEndpoints.Error(BookingErrorCodes.InvalidRequest);
    }

    if (store.GetGuest(request.GuestId) is null)
    {
        return HotelEndpoints.Error("GUEST_NOT_FOUND");
    }

    using var transaction = store.Begin();
    if (!store.LockRate(request.RoomId, request.RoomRevision))
    {
        return Results.Conflict(new { errorCode = "STALE_ROOM" });
    }
    var result = await bookings.CreateAsync(request, cancellationToken);
    if (result.Success)
    {
        transaction.Commit();
        return Results.Created($"/api/bookings/{result.Booking.Id}", store.Find(result.Booking.Id)!.ToDto());
    }

    var error = new { errorCode = result.ErrorCode };

    return result.ErrorCode switch
    {
        RoomErrorCodes.RoomNotFound => Results.NotFound(error),
        RoomErrorCodes.RoomNotAvailable => Results.Conflict(error),
        _ => Results.BadRequest(error)
    };
});

app.MapGet("/api/bookings/{id:guid}", async (
    Guid id,
    BookingService bookings,
    CancellationToken cancellationToken) =>
{
    var booking = await bookings.GetByIdAsync(id, cancellationToken);
    return booking is null
        ? Results.NotFound(new { errorCode = BookingErrorCodes.BookingNotFound })
        : Results.Ok(booking);
});

app.Run();

// Нужен для WebApplicationFactory<Program> в интеграционных тестах
public partial class Program
{
}
