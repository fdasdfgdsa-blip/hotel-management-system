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
$env:Hotel__AdminPassword = 'YOUR_ADMIN_PASSWORD'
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

## Вход в систему

По адресу http://localhost:5282/ гость вводит имя, подбирает номер и управляет своими бронированиями в этом браузере. Кабинет связан с защищённым cookie на 30 дней. Для другого гостя используйте отдельный профиль браузера. Администратор открывает http://localhost:5282/admin/ и вводит логин admin и пароль из Hotel__AdminPassword. Базовые HTTP-учётные данные предназначены для локальной демонстрации. Для удалённого размещения требуется HTTPS.

- [Руководство пользователя](docs/user-guide.md)
- [Контракт HTTP API](docs/contracts.md)
- [База данных и транзакции](docs/database.md)
- [Архитектура](docs/architecture.md)
- [Проверка результата](docs/testing.md)
- [Итоговый отчёт о доработке](docs/completion.md)
