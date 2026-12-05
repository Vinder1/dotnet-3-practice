# Keycloak

Keycloak используется как OIDC-провайдер для `RegistrationCoreService` и `ApprovalService`.
Локальный JWT, который выдаёт `/api/auth/login`, продолжает работать как fallback.

## Переменные окружения

Добавьте в `.env` (см. `.env.example`):

```dotenv
KEYCLOAK_DB=keycloak
KEYCLOAK_PORT=8090
KEYCLOAK_MANAGEMENT_PORT=9000
KEYCLOAK_ADMIN_USERNAME=admin
KEYCLOAK_ADMIN_PASSWORD=admin
```

`POSTGRES_USER` и `POSTGRES_PASSWORD` используются и для базы Keycloak.

## Запуск

```bash
docker compose up -d keycloak
```

- Админка: http://localhost:8090 (логин/пароль из `KEYCLOAK_ADMIN_*`)
- Realm: `dotnet-practice`
- Клиент для сервисов: `registration-core-api`
- Client secret: `dev-only-keycloak-client-secret`
- Публичный клиент для Swagger/Scalar: `dotnet-practice-swagger` (Authorization Code + PKCE)

Realm импортируется из `realm-export.json` при первом запуске. Чтобы применить изменения
realm-файла повторно, удалите volume Keycloak и запустите его снова:

```bash
docker compose down
docker volume rm dotnet-3-practice_keycloak-pgdata
docker compose up -d keycloak
```

## Тестовые пользователи

| Пользователь | Пароль   | Роли         |
| ------------ | -------- | ------------ |
| `alice`      | `alice123` | `user`     |
| `admin`      | `admin123` | `user`, `admin` |

## Получение токена

Токен через direct access grant:

```bash
curl -s \
  -X POST http://localhost:8090/realms/dotnet-practice/protocol/openid-connect/token \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "client_id=registration-core-api" \
  -d "client_secret=dev-only-keycloak-client-secret" \
  -d "grant_type=password" \
  -d "username=alice" \
  -d "password=alice123"
```

Полученный `access_token` передавайте в API как `Authorization: Bearer <token>`.
В Swagger/Scalar его можно вставить в поле Bearer-токена.

## Ручная проверка через Swagger/Scalar

1. Откройте Swagger:

   - Registration Core Service: http://localhost:8080/swagger/index.html
   - Approval Service: http://localhost:8081/swagger/index.html

   Или Scalar:

   - http://localhost:8080/scalar/
   - http://localhost:8081/scalar/

2. Нажмите **Authorize** и выберите схему **Keycloak** (не `Bearer`).
3. Войдите пользователем `alice` / `alice123`.
4. После возврата в Swagger выполните:

   - `GET /api/users?createdFrom=2000-01-01T00:00:00Z` в Registration Core Service;
   - `POST /api/users/me` в Registration Core Service — создаёт/находит локального
     пользователя, привязанного к Keycloak;
   - `GET /api/approval-requests` в Approval Service;
   - `POST /api/approval-requests` в Approval Service — создание заявки от `alice`;
   - под `admin`/`admin123`: `POST /api/approval-requests/{id}/approve` —
     согласование заявки, созданной `alice`.

Все запросы должны вернуть `200`/`201`. Без авторизации — `401`.

Схема `Bearer` в Swagger остаётся для ручной вставки локального JWT или
access token, полученного через `curl`.

## Маппинг Keycloak-пользователей на локальных

При вызове `POST /api/users/me` (ApprovalService делает это автоматически при
первом запросе с Keycloak-токеном) сервис находит локального пользователя:

1. по claim `sub`, сохранённому в `Users.KeycloakSubject`;
2. если не найден — по `email` (если `email_verified=true`), затем по
   `preferred_username`;
3. если локального пользователя нет — создаёт нового с `KeycloakSubject = sub`,
   именем из `preferred_username` и email из `email`.

После этого `ApprovalService` через `IClaimsTransformation` вызывает
`POST /api/users/me`, получает числовой `id` и добавляет его в claim
`local_user_id`. Все операции с заявками используют этот локальный ID.

Важно: клиенты Keycloak должны иметь client scope `basic` в
`defaultClientScopes`. В новых версиях Keycloak именно там находится маппер
claim `sub`; без него токен не содержит `sub`, и маппинг не работает.

## Как это подключено в сервисах

- В `AuthExtensions` зарегистрированы две JWT-схемы: `LocalJwt` и `Keycloak`.
- Схема `JwtSelector` выбирает провайдера по claim `iss` токена:
  - issuer Keycloak → схема `Keycloak`;
  - всё остальное → `LocalJwt`.
- Keycloak-схема проверяет подпись по JWKS, issuer и audience `registration-core-api`.
- В Docker `Keycloak__MetadataAddress` указывает на внутренний адрес Keycloak,
  а `Keycloak__Authority` — на публичный, чтобы `iss` токенов совпадал с тем,
  что видят клиенты на хосте.

Конфигурация в `appsettings.json`:

```json
"Keycloak": {
  "Enabled": true,
  "Authority": "http://localhost:8090/realms/dotnet-practice",
  "MetadataAddress": "",
  "Audience": "registration-core-api",
  "ValidIssuers": [],
  "RequireHttpsMetadata": false,
  "SwaggerClientId": "dotnet-practice-swagger",
  "ScalarRedirectUri": "http://localhost:8080/scalar/"
}
```

## Локальный JWT

Локальный JWT из `/api/auth/login` продолжает работать: `sub`/`NameIdentifier`
содержит числовой ID, поэтому маппинг для него не нужен — сервис сразу
использует существующего локального пользователя.
