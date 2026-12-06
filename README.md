# Информационная система управления гостиницей

Локальное веб-приложение на C# и ASP.NET Core (.NET 9). Система ведёт каталог номеров, карточки гостей, бронирования и дополнительные услуги. При запуске создаётся таблицы PostgreSQL и добавляются три номера и две услуги.

## Сборка и запуск

Из корня проекта с установленным .NET SDK 9 и работающим PostgreSQL выполните команды.
Сначала создайте пустую базу `hotel_management` через pgAdmin или командой
`createdb -U postgres hotel_management`. Для интеграционных тестов создайте
отдельную базу `hotel_management_test`. Используйте роль с правом создавать
таблицы и схемы в этих базах.

Пример для PowerShell. Подставьте имя роли, пароль и порт вашей установки.

```powershell
$env:ConnectionStrings__Hotel = 'Host=localhost;Port=5432;Database=hotel_management;Username=postgres;Password=YOUR_PASSWORD'
$env:HOTEL_TEST_CONNECTION_STRING = 'Host=localhost;Port=5432;Database=hotel_management_test;Username=postgres;Password=YOUR_PASSWORD'
dotnet restore
dotnet build --no-restore
dotnet test --no-build
dotnet run --project src/HotelManagement.Api --no-launch-profile -- --urls http://localhost:5282
```

Проект можно открыть из файла `HotelManagement.sln` в Visual Studio, Rider или VS Code с C# Dev Kit. Приложение создаёт таблицы в указанной базе при первом запуске. Пароль хранится в настройках окружения.

Откройте в браузере http://localhost:5282. В интерфейсе доступны номера,
бронирования, гости и услуги. Для альтернативного запуска см. [Docker](docs/deployment.md).

## Пример запроса к API

Во втором окне PowerShell выполните:

```powershell
$api = 'http://localhost:5282/api'
Invoke-RestMethod "$api/rooms"
$guest = Invoke-RestMethod "$api/guests" -Method Post -ContentType 'application/json' -Body '{"name":"Demo Guest"}'
$room = '11111111-1111-1111-1111-111111111101'
$arrival = (Get-Date).AddDays(1).ToString('yyyy-MM-dd')
$departure = (Get-Date).AddDays(3).ToString('yyyy-MM-dd')
$request = @{
    guestId = $guest.id
    roomId = $room
    checkInDate = $arrival
    checkOutDate = $departure
} | ConvertTo-Json
$booking = Invoke-RestMethod "$api/bookings" -Method Post -ContentType 'application/json' -Body $request
Invoke-RestMethod "$api/bookings/$($booking.id)"
Invoke-RestMethod "$api/bookings/$($booking.id)/cancel" -Method Post
```

Учебный API предназначен для локального запуска с демонстрационными данными. Идентификация пользователей и контроль прав по ролям в этой версии отсутствуют.

- [Руководство пользователя](docs/user-guide.md)
- [Контракт HTTP API](docs/contracts.md)
- [База данных и транзакции](docs/database.md)
- [Архитектура](docs/architecture.md)
- [Проверка результата](docs/testing.md)
- [Итоговый отчёт о доработке](docs/completion.md)
