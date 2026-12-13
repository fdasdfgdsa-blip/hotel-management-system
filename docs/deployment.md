# Развёртывание HotelManagement v1.1.2

[К началу проекта](../README.md) · [Зависимости](dependencies.md) · [Проверка запуска](testing.md)

Все команды приведены для PowerShell из каталога решения. Выберите один способ запуска. Для демонстрации на чистом компьютере проще всего Docker, для отладки с точками останова — Visual Studio.

| Способ | Приложение | PostgreSQL | Где задать параметры |
|---|---|---|---|
| Docker Compose | http://127.0.0.1:5282 | Сервис `db` в сети Compose | `.env` в корне |
| Visual Studio, профиль Hotel Local | http://127.0.0.1:5283 | Локальный сервер, обычно порт 5432 | `src/HotelManagement.Api/appsettings.Local.json` |
| .NET CLI по инструкции ниже | http://127.0.0.1:5282 | Локальный сервер | Переменные текущего процесса PowerShell |

В адресе администратора добавьте `/admin/`. Docker и локальный PostgreSQL по умолчанию используют разные базы. При смене способа запуска данные автоматически не переносятся.

## 1. Получение проекта

Для получения программы вместе с последними документами выполните команды ниже. При загрузке ZIP распакуйте весь архив, включая `.env.example`.

```powershell
git clone https://github.com/fdasdfgdsa-blip/hotel-management-system.git
Set-Location hotel-management-system
Get-Item HotelManagement.sln, docker-compose.yml, .env.example
```

## 2. Docker Desktop

Запустите Docker Desktop с Linux-контейнерами. На первом запуске нужны интернет и свободный порт 5282.

```powershell
docker version
docker compose version
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
notepad .env
```

Замените примеры в файле длинными разными паролями из букв и цифр. `HOTEL_DB_PASSWORD` задаёт начальный пароль роли `hotel` в базе `hotel_management`. `HOTEL_ADMIN_PASSWORD` нужен для входа в браузере под именем `admin`. Сохраните файл как `.env` без расширения `.txt`.

```powershell
docker compose up --build -d --wait
docker compose ps
Invoke-RestMethod http://127.0.0.1:5282/api/rooms
```

[Dockerfile](../Dockerfile) собирает API и статические файлы. [Compose](../docker-compose.yml) запускает PostgreSQL 18, ждёт готовности базы и запускает приложение. Проверка готовности `hotel` запрашивает каталог по HTTP. При первой инициализации в каталоге появляются 101, 102 и 201. Время приложения — московское.

| Действие | Команда | Что остаётся |
|---|---|---|
| Остановить | `docker compose stop` | Контейнеры и тома |
| Продолжить | `docker compose start` | Те же данные |
| Убрать контейнеры и сеть | `docker compose down` | Тома с базой и ключами |
| Пересобрать и запустить | `docker compose up --build -d --wait` | Данные прежнего проекта Compose |
| Удалить тестовую установку целиком | `docker compose down --volumes --rmi local` | Исходники и локальные файлы настроек |

**Последняя команда удаляет базу и ключи гостевых сессий.** Применяйте её только для ненужной тестовой установки. Обычное обновление не требует удаления томов.

### Резервная копия и обновление

1. Оставьте прежние `.env`, имя проекта Compose и тома `hotel_postgres` и `hotel_keys`. При переносе папки проверьте имя проекта через `docker compose ls`. Другое имя может создать пустые тома.
2. Перед обновлением сделайте копию работающей базы. Команды создают архив внутри контейнера и копируют его на компьютер без преобразования бинарных данных PowerShell.

```powershell
$backup = Join-Path $HOME ("hotel-" + (Get-Date -Format yyyyMMdd-HHmmss) + ".dump")
docker compose exec -T db pg_dump -U hotel -d hotel_management -Fc -f /tmp/hotel.dump
docker compose exec -T db pg_restore --list /tmp/hotel.dump
docker compose cp db:/tmp/hotel.dump $backup
Get-Item $backup
```

3. Убедитесь, что все команды выполнились успешно. Дамп содержит данные гостей. Храните его отдельно от репозитория. Он не включает ключи защиты cookie.
4. Для чистой ветки `main` выполните `git pull --ff-only origin main`. Для ZIP обновите исходные файлы в папке установки, сохранив параметры.
5. Выполните `docker compose up --build -d --wait`. При запуске сервер применит [схему](database.md). Проверьте прежнюю бронь, историю и суммы.

## 3. Подготовка локальной PostgreSQL

Для запуска без Docker установите [компоненты разработки](dependencies.md), запустите PostgreSQL и используйте московский часовой пояс на сервере приложения. Пример для локальной учебной установки с утилитами PostgreSQL в PATH и ролью `postgres`. Если базы уже созданы, повторять команды не нужно.

```powershell
createdb -h localhost -p 5432 -U postgres hotel_management
createdb -h localhost -p 5432 -U postgres hotel_management_test
```

Вторую базу используют только тесты. Вместо команд можно создать базы в pgAdmin. При использовании отдельной роли дайте ей права создания и изменения таблиц и представлений, а в тестовой базе — создания схем. Сама программа создаёт таблицы в указанной базе при первом запуске.

## 4. Visual Studio 2022

1. Установите нагрузку «ASP.NET и разработка веб-приложений» с поддержкой .NET 9. Выполните раздел 3.
2. Создайте `src/HotelManagement.Api/appsettings.Local.json`. Замените учебные значения паролей, при необходимости измените роль и порт.

```json
{
  "ConnectionStrings": {
    "Hotel": "Host=localhost;Port=5432;Database=hotel_management;Username=postgres;Password=YOUR_DB_PASSWORD"
  },
  "Hotel": { "AdminPassword": "YOUR_ADMIN_PASSWORD" }
}
```

3. Откройте `HotelManagement.sln`. В обозревателе решений щёлкните правой кнопкой по **HotelManagement.Api** и выберите «Назначить запускаемым проектом».
4. Выберите профиль **Hotel Local** и нажмите F5. Профиль задаёт окружение `Local`, поэтому сервер читает указанный JSON. Проверьте [кабинет гостя](http://127.0.0.1:5283/) и [кабинет администратора](http://127.0.0.1:5283/admin/).
5. Для остановки нажмите Shift+F5. Профили `http` и `https` используют окружение `Development`. Их настройки отличаются от [Hotel Local](../src/HotelManagement.Api/Properties/launchSettings.json).

## 5. Командная строка .NET

Выполните раздел 3. Подставьте значения для локальной базы. Переменные действуют в текущем окне PowerShell. Настройки Compose из `.env` при таком запуске автоматически не загружаются.

```powershell
$env:ConnectionStrings__Hotel = 'Host=localhost;Port=5432;Database=hotel_management;Username=postgres;Password=YOUR_DB_PASSWORD'
$env:Hotel__AdminPassword = 'YOUR_ADMIN_PASSWORD'
dotnet restore
dotnet build --no-restore
dotnet run --project src/HotelManagement.Api --no-launch-profile -- --urls http://127.0.0.1:5282
```

Проверьте главную страницу. Для остановки нажмите Ctrl+C. Необязательная переменная `Hotel__KeyDirectory` задаёт каталог ключей гостевых сессий. По умолчанию сервер использует `.hotel-keys` в корне приложения. Отдельная переменная `HOTEL_TEST_CONNECTION_STRING` описана в [инструкции тестирования](testing.md).

## 6. Диагностика

| Признак | Действия |
|---|---|
| Библиотеку классов нельзя запустить | Выберите проект Api и профиль Hotel Local |
| В Docker нет ответа | Проверьте `docker compose ps` и `docker compose logs --tail 80 hotel db` |
| Порт 5282 занят | Остановите другой экземпляр или выберите профиль на 5283 |
| Ошибка 28P01 после смены пароля | Верните пароль существующей роли. Правка `.env` не меняет пароль уже созданной базы |
| Отсутствует строка подключения или пароль | Проверьте выбранное окружение, путь к JSON и двойное подчёркивание в именах переменных |
| Вход администратора возвращает 401 | Проверьте имя `admin` и пароль приложения. Браузер может помнить прежние данные входа |
| Кабинет гостя пуст | Проверьте профиль браузера, адрес сайта, ключи и выбранную базу. Cookie для `localhost` и `127.0.0.1` различаются |
| Не стартуют тесты | Укажите отдельную тестовую базу и дайте роли право создавать схемы |

Система рассчитана на локальную демонстрацию. Порт приложения в Compose привязан к 127.0.0.1. Учётные данные HTTP Basic передаются в кодированном виде. Для внешнего размещения потребуются HTTPS, индивидуальные учётные записи, защищённое хранение ключей и резервных копий. Не публикуйте локальные пароли или журналы с персональными данными.
