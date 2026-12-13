# Проверка HotelManagement v1.1.2

[Настройка среды](deployment.md) · [Итоги выполнения](completion.md) · [Проверка через интерфейс](user-guide.md)

В этой версии 15 модульных и 27 интеграционных тестов .NET. Ещё четыре проверки выполняет Edge. Сценарии с реальными действиями пользователей в конце документа считаются отдельно.

## 1. Сервер и модули

Откройте PowerShell рядом с `HotelManagement.sln`. Нужны SDK и среда выполнения .NET 9. Для полного прогона подготовьте **отдельную** PostgreSQL 18 с правом создавать схемы. Контейнер `db` штатного Compose доступен только в сети контейнеров. В примере ниже используется локальный сервер, доступный с компьютера по порту 5432.

```powershell
$env:HOTEL_TEST_CONNECTION_STRING = 'Host=localhost;Port=5432;Database=hotel_management_test;Username=postgres;Password=YOUR_DB_PASSWORD'
dotnet restore
dotnet format --verify-no-changes
dotnet build
dotnet test
```

Подставьте свою роль и пароль. Базу создайте заранее по [инструкции](deployment.md). Запуск основного приложения для этих команд не требуется. [HotelApiFactory](../tests/HotelManagement.IntegrationTests/HotelApiFactory.cs) создаёт схему с уникальным именем, направляет туда подключение через SearchPath и удаляет схему при освобождении фабрики. Сценарии с календарём используют текущую дату сервера.

Только модульные тесты можно запустить без PostgreSQL:

```powershell
dotnet test tests/HotelManagement.UnitTests
```

## 2. Покрытие сценариев

Исходники находятся в [модульных](../tests/HotelManagement.UnitTests) и [интеграционных](../tests/HotelManagement.IntegrationTests) тестах. Внутри интеграционного проекта BookingRoomIntegrationTests проверяет совместную работу двух модулей в памяти. Тесты HTTP используют тестовый сервер и PostgreSQL.

| Сценарий | Тест или группа |
|---|---|
| Создание корректной брони | CreateAsync_FreeRoom_CreatesBookingAndReservesRoom |
| Прошедшие даты | PastArrivalIsRejected |
| Повторная бронь | PostBooking_SameRoomTwice_ReturnsCreatedThenConflict |
| Два одновременных запроса | TwoConcurrentBookingsYieldOneReservation, ответы 201 и 409 |
| Бронь закрытого номера | CheckInAndCheckOutRequireExpectedStatusAndBlockedRoomRejectsBookings |
| Несуществующий гость | UnknownGuestIsNotCreated |
| Ранний заезд | EarlyArrivalIsRejected |
| Выезд до заезда | CheckInAndCheckOutRequireExpectedStatusAndBlockedRoomRejectsBookings |
| Превышение срока проживания | OverdueStayPreventsSecondArrival |
| Отмена и повторное использование номера | BookingAndServicesPersistAndCancellationReleasesRoom |
| Стоимость ночей | CreateAsync_ThreeNights_CalculatesTotalPriceByNights |
| Стоимость и изменение услуг | ServicePricesAreFrozenAndOrdersCanChange |
| Доступ к чужой брони | AnotherGuestCannotReadOrCancel |
| Нет пароля или неверные данные | AnonymousAndInvalidCredentialsAreRejected |
| Повторный запуск приложения с прежней базой | BookingAndServicesPersistAndCancellationReleasesRoom |

В [ReviewTests.cs](../tests/HotelManagement.IntegrationTests/ReviewTests.cs) дополнительно проверяются архив, повторное открытие номера, услуги после отмены и раннего выезда, границы количества, регистр категории, сохранение номера в истории, конфликт двух редакторов и изменение тарифа после поиска.

## 3. Браузерные тесты

Нужны работающий сайт, Microsoft Edge, Node.js 24 и Playwright 1.62.1. Для воспроизводимости используйте отдельное демонстрационное развёртывание с исходными номерами и хотя бы одним доступным номером на проверяемый период. Пример для локального Docker с паролем без кавычек в `.env`.

```powershell
$tools = Join-Path $env:TEMP 'hotel-journal-tests'
npm install --prefix $tools playwright@1.62.1
$env:NODE_PATH = Join-Path $tools 'node_modules'
$env:HOTEL_ADMIN_PASSWORD = ((Get-Content .env | Where-Object { $_ -like 'HOTEL_ADMIN_PASSWORD=*' }) -split '=', 2)[1]
$env:HOTEL_TEST_PORT = '5282'
node --test tests/journal.test.cjs
```

Для другого порта измените `HOTEL_TEST_PORT`. При запуске через IDE укажите действующий пароль этого экземпляра. [Сценарии Edge](../tests/journal.test.cjs) подставляют ответы списка гостей и броней с двумя тёзками. Каталог читается с работающего сервера. Проверки не создают брони в базе.

1. Фильтры даты, статуса и номера сохраняют выбранную карточку гостя.
2. Обратный и пустой период скрывают результаты. Исправление дат возвращает список.
3. Enter сохраняет поиск. Два одинаковых имени различаются по идентификатору.
4. После изменения дат форма получает текущий период.

## 4. Проверки с реальными записями

Используйте тестовую установку. Для второго гостя откройте отдельный профиль браузера. Две обычные вкладки одного профиля используют общий cookie.

| Действия | Ожидаемый результат |
|---|---|
| Забронировать 101 на две ночи с сегодняшнего дня и добавить завтрак на завтра | В обоих кабинетах 5 000 ₽ за проживание, 500 ₽ за услуги, всего 5 500 ₽ |
| Заселить и выселить сегодня, обновить страницу гостя | Итог 5 000 ₽, три события в истории, резерв свободен |
| Открыть один номер в двух окнах. Изменить цену в первом, затем вместимость во втором | Устаревшее сохранение отклонено, новый тариф сохранён |
| Изменить цену после поиска гостя и нажать «Забронировать» | Показано обновлённое предложение, старая заявка не записана |
| Выбрать одинаковые даты двумя гостями и отправить заявки | Только одна активная бронь. У второго гостя обновлён список |
| Ввести ошибочный период, затем закрыть номер | Карточка сразу показывает закрытие |
| Архивировать свободный номер из другого окна и повторить поиск | Оставшиеся варианты отображаются |
| После выезда переименовать номер и перезапустить приложение с прежними томами | В каталоге новое обозначение, в истории прежнее |
| Проверить 120 букв без пробелов при ширине окна 375 пикселей | Нет горизонтальной прокрутки из-за длинного имени |

Если итог отличается, зафиксируйте версию, способ запуска, начальные данные, шаги, фактическое сообщение и HTTP-статус. Не прикладывайте пароли или cookie.
