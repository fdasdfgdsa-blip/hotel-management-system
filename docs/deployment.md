# Запуск в Docker

Из корня репозитория в PowerShell:

```powershell
Copy-Item .env.example .env
```

В файле `.env` задайте пароли для администратора гостиницы и учебной базы и запустите приложение.

```powershell
docker compose up --build -d
docker compose ps
Invoke-RestMethod http://localhost:5282/api/rooms
```

Откройте http://localhost:5282. Контейнер API запускается после готовности PostgreSQL. Порт приложения привязан к localhost. Данные PostgreSQL сохраняются в именованном томе.

Команда `docker compose down` останавливает контейнеры с сохранением тома. При следующем запуске ранее созданные записи остаются в базе.

Если сервис не запустился, посмотрите журналы.

```powershell
docker compose logs hotel db
```
