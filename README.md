# Информационная система управления гостиницей

Локальное веб-приложение на C# и ASP.NET Core (.NET 9). Система ведёт каталог номеров, карточки гостей, бронирования и дополнительные услуги. При запуске создаются таблицы PostgreSQL и добавляются три номера и две услуги.

[Скачать ZIP v1.1.2](https://github.com/fdasdfgdsa-blip/hotel-management-system/archive/refs/tags/v1.1.2.zip) · [Результаты проверки](docs/completion.md) · [Диагностика запуска](docs/deployment.md)

## Скачать и запустить

На странице тега `v1.1.2` скачайте **Source code (zip)** и распакуйте архив целиком. Извлеките файлы до открытия решения. Команды ниже выполняются в папке с `HotelManagement.sln`.

### Docker Desktop

Для обновления используйте [инструкцию перехода](docs/deployment.md) и сохраните прежний .env. При первом запуске откройте Docker Desktop в режиме Linux-контейнеров. Скопируйте пример настроек и задайте свои пароли в файле `.env`.

```powershell
Copy-Item .env.example .env
notepad .env
docker compose up --build -d --wait
```

Откройте [кабинет гостя](http://localhost:5282/) или [кабинет администратора](http://localhost:5282/admin/). Логин администратора — `admin`, пароль задаётся в `HOTEL_ADMIN_PASSWORD`. PostgreSQL запускается в составе проекта. Для остановки выполните `docker compose down`.

### Visual Studio 2022

Установите поддержку ASP.NET и .NET 9, запустите PostgreSQL и создайте базу `hotel_management`. В папке `src/HotelManagement.Api` создайте файл `appsettings.Local.json` со своими параметрами:

```json
{
  "ConnectionStrings": {
    "Hotel": "Host=localhost;Port=5432;Database=hotel_management;Username=postgres;Password=YOUR_DB_PASSWORD"
  },
  "Hotel": { "AdminPassword": "YOUR_ADMIN_PASSWORD" }
}
```

Откройте решение, выберите запускаемый проект **HotelManagement.Api**, профиль **Hotel Local** и нажмите **F5**. Откроется http://127.0.0.1:5283/. Локальные настройки исключены из Git.

## Сборка и запуск из PowerShell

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
