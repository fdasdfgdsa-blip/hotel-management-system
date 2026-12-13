# Проверка v1.1.1

В корне решения задайте HOTEL_TEST_CONNECTION_STRING для отдельной PostgreSQL 18 с разрешением создавать схемы. Пример PowerShell приведён в README. HotelApiFactory создаёт уникальные схемы и удаляет их после теста. Проверки календаря привязаны к текущей дате сервера.

```powershell
dotnet restore
dotnet format --verify-no-changes
dotnet build
dotnet test
```

| Сценарий | Проверка |
|---|---|
| Корректная бронь, цена ночей, повторная попытка | BookingServiceTests, BookingApiTests |
| Даты в прошлом, неизвестный гость, ранний заезд | PastArrivalIsRejected, UnknownGuestIsNotCreated, EarlyArrivalIsRejected |
| Одна комната, два параллельных запроса от разных гостей | TwoConcurrentBookingsYieldOneReservation, ответы 201 и 409 |
| Закрытый номер, выезд без заезда и недопустимые статусы | CheckInAndCheckOutRequireExpectedStatusAndBlockedRoomRejectsBookings |
| Просрочка и история | OverdueStayPreventsSecondArrival с переносом плановых дат в тестовой схеме |
| Сохранение после перезапуска, стоимость, отмена и повторная бронь | BookingAndServicesPersistAndCancellationReleasesRoom |
| Цена на дату заказа, разные дни, количество и отмена позиции | ServicePricesAreFrozenAndOrdersCanChange |
| Чужие данные, доступ без пароля и с неверным паролем | AnotherGuestCannotReadOrCancel, AnonymousAndInvalidCredentialsAreRejected |
| Создание и редактирование номера, дубль, архив | CatalogValidationAndArchive |

Ручная проверка в браузере: забронировать 101 с сегодняшнего дня на две ночи, добавить завтрак на завтра, найти гостя в журнале, заселить и выселить. До выезда ожидаются 5000 ₽ проживания, 500 ₽ за услугу и 5500 ₽ всего. Сразу после выезда сегодня ожидаются 5000 ₽ проживания, 0 ₽ за услуги и 5000 ₽ всего. События в карточке должны идти в порядке Created, CheckedIn, CheckedOut. [Результаты и снимки](completion.md).

## Регрессионные проверки 1.1.1

В dotnet test входят CancelledBookingExcludesServices и EarlyCheckoutKeepsOnlyElapsedServices. Второй тест проверяет одновременно прошедшую и будущую услугу. Всего 36 тестов .NET.

Ещё два теста журнала запускаются отдельно. Нужны Node.js 24, Microsoft Edge и Playwright. Откройте PowerShell в корне после запуска приложения на порту 5282 с исходным номером 101. Пример использует пароль из локального .env и устанавливает библиотеку во временную папку.

```powershell
$tools = Join-Path $env:TEMP 'hotel-journal-tests'
npm install --prefix $tools playwright@1.62.1
$env:NODE_PATH = Join-Path $tools 'node_modules'
$env:HOTEL_ADMIN_PASSWORD = ((Get-Content .env | Where-Object { $_ -like 'HOTEL_ADMIN_PASSWORD=*' }) -split '=', 2)[1]
node --test tests/journal.test.cjs
```

При другом порте задайте HOTEL_TEST_PORT. Браузер подставляет тестовые ответы для двух тёзок и их броней без записи в базу. Первый тест меняет дату, статус и номер, затем сбрасывает фильтры. Второй проверяет обратный период, равные даты и восстановление списка после исправления.
