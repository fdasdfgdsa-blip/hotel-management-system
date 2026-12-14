# Зависимости и окружение v1.2.0

[Инструкция запуска](deployment.md) · [Тесты](testing.md)

| Задача | Что установить |
|---|---|
| Демонстрация через контейнеры | Docker Desktop, Linux-контейнеры, Docker Compose v2 с поддержкой `--wait`, браузер |
| Локальная сборка | .NET SDK 9, ASP.NET Core 9, PostgreSQL 18, доступ к NuGet |
| Отладка с F5 | Visual Studio 2022 с поддержкой .NET 9 и веб-разработки |
| Браузерные проверки | Node.js 24, Playwright 1.62.1, Microsoft Edge |
| Получение истории и обновлений | Git. Для запуска из распакованного ZIP Git не требуется |

Все проекты решения используют `net9.0`. В [Dockerfile](../Dockerfile) сборка выполняется в `mcr.microsoft.com/dotnet/sdk:9.0`, приложение запускается в `mcr.microsoft.com/dotnet/aspnet:9.0`. В составе [Compose](../docker-compose.yml) используется образ `postgres:18`. На компьютере с Docker не требуется отдельно устанавливать SDK и PostgreSQL для запуска сайта.

## Пакеты решения

| Пакет | Версия | Назначение |
|---|---|---|
| Npgsql | 9.0.4 | SQL-запросы и транзакции PostgreSQL в Api |
| Microsoft.Extensions.Logging.Abstractions | 9.0.0 | Журналирование в Booking и Rooms |
| Microsoft.AspNetCore.Mvc.Testing | 9.0.0 | Тестовый сервер через WebApplicationFactory |
| Microsoft.NET.Test.Sdk | 17.12.0 | Обнаружение и запуск тестов |
| xunit / xunit.runner.visualstudio | 2.9.2 / 2.8.2 | Тесты и адаптер запуска |
| coverlet.collector | 6.0.2 | Сбор покрытия по запросу |

Версии заданы в файлах проектов внутри [src](../src) и [tests](../tests). Команда `dotnet restore` восстанавливает пакеты. Браузер загружает HTML, CSS и JavaScript из `wwwroot` без отдельной сборки. Node.js нужен только для дополнительных тестов интерфейса.
