# Resale Marketplace API

## Локальний запуск

1. Встанови .NET 10, запусти Docker Desktop і відкрий ResaleMarketplace.sln у Rider.
2. Для окремої бази фінального проєкту запусти PostgreSQL на порту 5434. Команда нижче створює контейнер і том для локальних даних. Для наявного контейнера використай docker start resale-marketplace-postgres.

### PowerShell

    docker run -d --name resale-marketplace-postgres -p 127.0.0.1:5434:5432 -e POSTGRES_PASSWORD=resale-local -e POSTGRES_DB=resale-marketplace-db -v resale-marketplace-data:/var/lib/postgresql/data postgres:17-alpine

3. У профілі запуску API задай змінну ConnectionStrings__DefaultConnection зі значенням:

    Host=127.0.0.1;Port=5434;Database=resale-marketplace-db;Username=postgres;Password=resale-local

4. Вкажи параметри Clerk з наступного розділу. Запусти профіль Api: http. Застосунок сам застосує міграції. У браузері відкриється [каталог REWEAR](http://localhost:5179/). Для демонстрації запитів відкрий [Swagger](http://localhost:5179/swagger).

У каталозі натисни **Продати річ**. До оголошення можна додати одне фото JPEG, PNG або WebP до 2 МБ. Модератор бачить фото одразу, а покупці бачать його після схвалення.

## Модерація через Clerk

Створи застосунок у [Clerk Dashboard](https://dashboard.clerk.com/), якщо його ще немає. Для локального запуску задай змінні середовища в профілі Rider:

| Змінна | Значення |
| --- | --- |
| Clerk__PublishableKey | Публічний ключ Clerk для кнопки входу в браузері |
| Clerk__Issuer | HTTPS-адреса Frontend API твого Clerk-застосунку, як у JWT-полі iss |
| Clerk__JwtPublicKey | Публічний RSA JWT-ключ Clerk із Dashboard у форматі PEM. Переноси рядків можна передати як \n. |
| Clerk__AuthorizedParties__0 | Точний origin застосунку, який отримує токен, як у JWT-полі azp. Для каталогу в профілі Api: http використовуй http://localhost:5179. |
| Clerk__AdminUserIds__0 | ID адміністратора з Clerk, як у JWT-полі sub |

Для додаткових origin або адміністраторів продовж нумерацію змінних. Використовуй публічний JWT-ключ. За ротації ключа онови конфігурацію API.

Увійди через Clerk у клієнтському застосунку. В активній сесії отримай токен через Clerk.session.getToken(). У Swagger відкрий **Authorize** і встав токен. Swagger додасть заголовок Authorization зі схемою Bearer.

Маршрути схвалення й відхилення повертають 401 для відсутнього або недійсного токена, 403 для дійсної сесії без прав адміністратора. API використовує список дозволених Clerk user ID для доступу адміністратора. Каталог залишається публічним.

Інтеграційні тести запускаються з Docker через dotnet test ResaleMarketplace.sln. Тести підписують JWT окремим тестовим RSA-ключем.
## Демонстрація в Swagger

Використай нову назву, якщо оголошення з прикладу вже існує. Зразки запитів також є в src/Api/Api.http.

| Крок | Запит | Очікуваний результат |
| --- | --- | --- |
| 1. Створи оголошення з quantity = 1 | POST /listings | 201, статус Pending, availableQuantity = 1. Скопіюй id. |
| 2. Спробуй схвалити до авторизації | POST /listings/{id}/approve | 401. |
| 3. Авторизуйся токеном звичайного користувача й повтори запит | POST /listings/{id}/approve | 403. |
| 4. Заміни токен на токен адміністратора й схвали | POST /listings/{id}/approve | 200, статус Approved. |
| 5. Забронюй одну одиницю, передай {"quantity":1} | POST /listings/{id}/reservations | 201, повертається запис бронювання. |
| 6. Повтори бронювання | POST /listings/{id}/reservations | 409, доступних одиниць більше немає. |
| 7. Перевір оголошення | GET /listings/{id} | 200, статус Approved, availableQuantity = 0. |

На захисті відкрий ListingsController.cs, щоб показати маршрути й політику ClerkAdmin. У ClerkAuthentication.cs покажи перевірку токена та список дозволених ID адміністраторів. У ListingRepository.TryReserve поясни, як одна транзакція зберігає бронювання та зменшує залишок. В умові UPDATE PostgreSQL перевіряє статус і наявну кількість. У ListingsControllerTests.cs тест ShouldAllowOnlyOneConcurrentReservationForLastUnit перевіряє дві одночасні спроби, залишок і запис у PostgreSQL.

## Перевірка

З кореня рішення із запущеним Docker:

    dotnet test ResaleMarketplace.sln -c Release
