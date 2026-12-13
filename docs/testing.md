# Проверка v1.1.0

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

Ручная проверка в браузере: забронировать 101 с сегодняшнего дня на две ночи, добавить завтрак на завтра, найти гостя в журнале, заселить и выселить. Ожидаются 5000 ₽ проживания, 500 ₽ за услугу и 5500 ₽ всего. События в карточке должны идти в порядке Created, CheckedIn, CheckedOut. [Результаты и снимки](completion.md).
