using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using X.PagedList;
using X.PagedList.Mvc.Core;


var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<TelegramDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
var app = builder.Build();

// Основные маршруты
app.MapGet("/", HomePage);
app.MapGet("/groups", GroupsListPage);
app.MapGet("/groups/{id}", GroupDetailsPage);
app.MapGet("/users", UsersListPage);
app.MapGet("/users/{id}", UserDetailsPage);
app.MapPost("/groups/{id}/scrape", StartScraping);

app.Run();

// Обработчики запросов
async Task<IResult> HomePage(TelegramDbContext db)
{
    var stats = new
    {
        TotalGroups = await db.Groups.CountAsync(),
        TotalUsers = await db.Bios.CountAsync(),
        TotalMessages = await db.Messages.CountAsync() + await db.Comments.CountAsync(),
        LastUpdate = await db.Messages.MaxAsync(m => (DateTime?)m.Timestamp)
    };

    return Results.Text(GenerateHomePage(stats), "text/html");
}

async Task<IResult> GroupsListPage(TelegramDbContext db)
{
    var groups = await db.Groups
        .Select(g => new GroupSummaryDto
        {
            GroupId = g.GroupId,
            GroupName = g.GroupName,
            LastMessageDate = db.Messages
                .Where(m => m.GroupId == g.GroupId)
                .Max(m => (DateTime?)m.Timestamp),
            MessageCount = db.Messages.Count(m => m.GroupId == g.GroupId),
            UniqueUsers = db.Messages
                .Where(m => m.GroupId == g.GroupId)
                .Select(m => m.UserId)
                .Distinct()
                .Count()
        })
        .OrderByDescending(g => g.LastMessageDate)
        .ToListAsync();

    return Results.Text(GenerateGroupsPage(groups), "text/html");
}

async Task<IResult> GroupDetailsPage(TelegramDbContext db, long id, int? page)
{
    var group = await db.Groups.FindAsync(id);
    if (group == null) return Results.NotFound();

    int pageNumber = page ?? 1;
    int pageSize = 50;

    var topUsers = await db.Messages
        .Where(m => m.GroupId == id)
        .GroupBy(m => m.UserId)
        .Select(g => new
        {
            UserId = g.Key,
            MessageCount = g.Count(),
            LastActivity = g.Max(m => m.Timestamp)
        })
        .OrderByDescending(u => u.MessageCount)
        .Take(10)
        .ToListAsync();

    var totalMessages = await db.Messages.CountAsync(m => m.GroupId == id);
    var messages = await db.Messages
        .Where(m => m.GroupId == id)
        .OrderByDescending(m => m.Timestamp)
        .Include(m => m.Group)
        .Skip((pageNumber - 1) * pageSize)
        .Take(pageSize)
        .ToListAsync();

    var pagedMessages = new StaticPagedList<TelegramMessage>(
        messages,
        pageNumber,
        pageSize,
        totalMessages
    );

    return Results.Text(GenerateGroupDetailsPage(group, topUsers, pagedMessages), "text/html");
}

async Task<IResult> UsersListPage(TelegramDbContext db, int? page)
{
    int pageNumber = page ?? 1;
    int pageSize = 50;

    var totalCount = await db.Bios.CountAsync();
    var users = await db.Bios
        .OrderBy(u => u.UserId)
        .Skip((pageNumber - 1) * pageSize)
        .Take(pageSize)
        .Select(u => new UserListDto
        {
            UserId = u.UserId,
            Username = u.Username ?? "N/A",
            FirstName = u.FirstName ?? "",
            LastName = u.LastName ?? "",
            MessageCount = db.Messages.Count(m => m.UserId == u.UserId) +
                         db.Comments.Count(c => c.UserId == u.UserId)
        })
        .ToListAsync();

    var pagedUsers = new StaticPagedList<UserListDto>(
        users,
        pageNumber,
        pageSize,
        totalCount
    );

    return Results.Text(GenerateUsersPage(pagedUsers), "text/html");
}

async Task<IResult> UserDetailsPage(TelegramDbContext db, long id)
{
    var user = await db.Bios.FindAsync(id);
    if (user == null) return Results.NotFound();

    var messages = await db.Messages
        .Where(m => m.UserId == id)
        .Include(m => m.Group)
        .OrderByDescending(m => m.Timestamp)
        .Take(50)
        .ToListAsync();

    var groups = await db.Messages
        .Where(m => m.UserId == id)
        .GroupBy(m => m.Group)
        .Select(g => new UserGroupActivityDto
        {
            GroupId = g.Key.GroupId,
            GroupName = g.Key.GroupName,
            MessageCount = g.Count(),
            LastActivity = g.Max(m => m.Timestamp)
        })
        .OrderByDescending(g => g.MessageCount)
        .ToListAsync();

    return Results.Text(GenerateUserDetailsPage(user, messages, groups), "text/html");
}

IResult StartScraping(long id)
{
    // Здесь будет логика запуска скраппинга
    return Results.Redirect($"/groups/{id}?scraping_started=true");
}

// Генераторы HTML
string GenerateHomePage(dynamic stats)
{
    return $@"
        <!DOCTYPE html>
        <html lang=""ru"">
        <head>
            <meta charset=""UTF-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
            <title>Telegram Analytics</title>
            <link href=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css"" rel=""stylesheet"">
            <style>
                .stat-card {{ transition: transform 0.3s; }}
                .stat-card:hover {{ transform: translateY(-5px); box-shadow: 0 10px 20px rgba(0,0,0,0.1); }}
            </style>
        </head>
        <body>
            <nav class=""navbar navbar-expand-lg navbar-dark bg-dark"">
                <div class=""container"">
                    <a class=""navbar-brand"" href=""/"">TG Analytics</a>
                    <div class=""collapse navbar-collapse"" id=""navbarNav"">
                        <ul class=""navbar-nav"">
                            <li class=""nav-item""><a class=""nav-link"" href=""/groups"">Каналы</a></li>
                            <li class=""nav-item""><a class=""nav-link"" href=""/users"">Пользователи</a></li>
                        </ul>
                    </div>
                </div>
            </nav>

            <div class=""container mt-4"">
                <h1 class=""mb-4"">Telegram Analytics Dashboard</h1>
                
                <div class=""row mb-4"">
                    <div class=""col-md-3"">
                        <div class=""card stat-card text-white bg-primary"">
                            <div class=""card-body"">
                                <h5 class=""card-title"">Каналы</h5>
                                <p class=""card-text display-4"">{stats.TotalGroups}</p>
                            </div>
                        </div>
                    </div>
                    <div class=""col-md-3"">
                        <div class=""card stat-card text-white bg-success"">
                            <div class=""card-body"">
                                <h5 class=""card-title"">Пользователи</h5>
                                <p class=""card-text display-4"">{stats.TotalUsers}</p>
                            </div>
                        </div>
                    </div>
                    <div class=""col-md-3"">
                        <div class=""card stat-card text-white bg-info"">
                            <div class=""card-body"">
                                <h5 class=""card-title"">Сообщения</h5>
                                <p class=""card-text display-4"">{stats.TotalMessages}</p>
                            </div>
                        </div>
                    </div>
                    <div class=""col-md-3"">
                        <div class=""card stat-card text-white bg-warning"">
                            <div class=""card-body"">
                                <h5 class=""card-title"">Последнее обновление</h5>
                                <p class=""card-text"">{stats.LastUpdate:dd.MM.yyyy HH:mm}</p>
                            </div>
                        </div>
                    </div>
                </div>

                <div class=""card"">
                    <div class=""card-body"">
                        <h5 class=""card-title"">Быстрые действия</h5>
                        <a href=""/groups"" class=""btn btn-primary me-2"">Просмотр каналов</a>
                        <a href=""/users"" class=""btn btn-success"">Просмотр пользователей</a>
                    </div>
                </div>
            </div>

            <script src=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js""></script>
        </body>
        </html>
    ";
}

string GenerateGroupsPage(IEnumerable<GroupSummaryDto> groups)
{
    var sb = new StringBuilder();
    sb.Append(@"
        <!DOCTYPE html>
        <html lang=""ru"">
        <head>
            <meta charset=""UTF-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
            <title>Список каналов</title>
            <link href=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css"" rel=""stylesheet"">
            <link rel=""stylesheet"" href=""https://cdn.jsdelivr.net/npm/bootstrap-icons@1.10.0/font/bootstrap-icons.css"">
            <style>
                .table-hover tbody tr:hover { background-color: rgba(0, 123, 255, 0.05); }
            </style>
        </head>
        <body>
            <nav class=""navbar navbar-expand-lg navbar-dark bg-dark"">
                <div class=""container"">
                    <a class=""navbar-brand"" href=""/"">TG Analytics</a>
                    <div class=""collapse navbar-collapse"" id=""navbarNav"">
                        <ul class=""navbar-nav"">
                            <li class=""nav-item""><a class=""nav-link active"" href=""/groups"">Каналы</a></li>
                            <li class=""nav-item""><a class=""nav-link"" href=""/users"">Пользователи</a></li>
                        </ul>
                    </div>
                </div>
            </nav>

            <div class=""container mt-4"">
                <div class=""d-flex justify-content-between align-items-center mb-4"">
                    <h1>Каналы и группы</h1>
                    <span class=""badge bg-primary"">Всего: " + groups.Count() + @"</span>
                </div>
                
                <div class=""table-responsive"">
                    <table class=""table table-hover"">
                        <thead class=""table-light"">
                            <tr>
                                <th>ID</th>
                                <th>Название</th>
                                <th>Последнее сообщение</th>
                                <th>Сообщения</th>
                                <th>Участники</th>
                                <th>Действия</th>
                            </tr>
                        </thead>
                        <tbody>
    ");

    foreach (var group in groups)
    {
        sb.Append($@"
            <tr>
                <td>{group.GroupId}</td>
                <td>
                    <a href=""/groups/{group.GroupId}"">{WebUtility.HtmlEncode(group.GroupName)}</a>
                </td>
                <td>{(group.LastMessageDate.HasValue ? group.LastMessageDate.Value.ToString("dd.MM.yyyy HH:mm") : "N/A")}</td>
                <td><span class=""badge bg-info"">{group.MessageCount}</span></td>
                <td><span class=""badge bg-secondary"">{group.UniqueUsers}</span></td>
                <td>
                    <a href=""/groups/{group.GroupId}"" class=""btn btn-sm btn-primary"">
                        <i class=""bi bi-eye""></i> Просмотр
                    </a>
                </td>
            </tr>
        ");
    }

    sb.Append(@"
                        </tbody>
                    </table>
                </div>
                
                <div class=""mt-4"">
                    <a href=""/"" class=""btn btn-outline-secondary"">
                        <i class=""bi bi-arrow-left""></i> На главную
                    </a>
                </div>
            </div>

            <script src=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js""></script>
        </body>
        </html>
    ");

    return sb.ToString();
}

string GenerateGroupDetailsPage(Group group, dynamic topUsers, IPagedList<TelegramMessage> messages)
{
    var sb = new StringBuilder();
    sb.Append($@"
        <!DOCTYPE html>
        <html lang=""ru"">
        <head>
            <meta charset=""UTF-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
            <title>Канал: {WebUtility.HtmlEncode(group.GroupName)}</title>
            <link href=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css"" rel=""stylesheet"">
            <link rel=""stylesheet"" href=""https://cdn.jsdelivr.net/npm/bootstrap-icons@1.10.0/font/bootstrap-icons.css"">
            <style>
                .message-preview {{ 
                    cursor: pointer; 
                    transition: background-color 0.2s;
                    max-width: 300px;
                    overflow: hidden;
                    text-overflow: ellipsis;
                    white-space: nowrap;
                }}
                .message-preview:hover {{ background-color: #f8f9fa; }}
                .full-message {{ white-space: pre-wrap; word-break: break-word; }}
            </style>
        </head>
        <body>
            <!-- Навигация (без изменений) -->
            
            <div class=""container mt-4"">
                <!-- Заголовок группы (без изменений) -->
                
                <div class=""row"">
                    <!-- Топ пользователей (без изменений) -->
                    
                    <div class=""col-md-8"">
                        <div class=""card"">
                            <div class=""card-header bg-secondary text-white"">
                                <i class=""bi bi-chat-text-fill""></i> Последние сообщения
                            </div>
                            <div class=""card-body p-0"">
                                <table class=""table table-hover mb-0"">
                                    <thead>
                                        <tr>
                                            <th>Дата</th>
                                            <th>Пользователь</th>
                                            <th>Сообщение</th>
                                        </tr>
                                    </thead>
                                    <tbody>
    ");

    foreach (var message in messages)
    {
        var preview = message.Text.Length > 100
            ? WebUtility.HtmlEncode(message.Text.Substring(0, 100)) + "..."
            : WebUtility.HtmlEncode(message.Text);

        sb.Append($@"
            <tr>
                <td>{message.Timestamp:dd.MM.yy HH:mm}</td>
                <td>
                    <a href=""/users/{message.UserId}"">#{message.UserId}</a>
                </td>
                <td class=""message-preview"" 
                    data-bs-toggle=""modal"" 
                    data-bs-target=""#messageModal""
                    data-message-id=""{message.MessageId}""
                    data-full-text=""{WebUtility.HtmlEncode(message.Text)}"">
                    {preview}
                </td>
            </tr>
        ");
    }

    sb.Append(@"
                                    </tbody>
                                </table>
                            </div>
                        </div>
                        
                        <!-- Пагинация (без изменений) -->
                    </div>
                </div>
                
                <!-- Кнопка назад (без изменений) -->
            </div>

            <!-- Модальное окно для полного текста -->
            <div class=""modal fade"" id=""messageModal"" tabindex=""-1"">
                <div class=""modal-dialog modal-lg"">
                    <div class=""modal-content"">
                        <div class=""modal-header"">
                            <h5 class=""modal-title"">Полный текст сообщения</h5>
                            <button type=""button"" class=""btn-close"" data-bs-dismiss=""modal""></button>
                        </div>
                        <div class=""modal-body"">
                            <div class=""full-message"" id=""fullMessageText""></div>
                        </div>
                        <div class=""modal-footer"">
                            <button type=""button"" class=""btn btn-secondary"" data-bs-dismiss=""modal"">Закрыть</button>
                        </div>
                    </div>
                </div>
            </div>

            <script src=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js""></script>
            <script>
                document.addEventListener('DOMContentLoaded', function() {
                    const messageModal = document.getElementById('messageModal');
                    
                    messageModal.addEventListener('show.bs.modal', function(event) {
                        const trigger = event.relatedTarget;
                        const fullText = trigger.getAttribute('data-full-text');
                        const messageId = trigger.getAttribute('data-message-id');
                        
                        document.getElementById('fullMessageText').textContent = fullText;
                        document.querySelector('.modal-title').textContent = 
                            `Сообщение #${messageId}`;
                    });
                });
            </script>
        </body>
        </html>
    ");

    return sb.ToString();
}

string GenerateUsersPage(IPagedList<UserListDto> users)
{
    var sb = new StringBuilder();
    sb.Append(@"
        <!DOCTYPE html>
        <html lang=""ru"">
        <head>
            <meta charset=""UTF-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
            <title>Пользователи</title>
            <link href=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css"" rel=""stylesheet"">
            <link rel=""stylesheet"" href=""https://cdn.jsdelivr.net/npm/bootstrap-icons@1.10.0/font/bootstrap-icons.css"">
        </head>
        <body>
            <nav class=""navbar navbar-expand-lg navbar-dark bg-dark"">
                <div class=""container"">
                    <a class=""navbar-brand"" href=""/"">TG Analytics</a>
                    <div class=""collapse navbar-collapse"" id=""navbarNav"">
                        <ul class=""navbar-nav"">
                            <li class=""nav-item""><a class=""nav-link"" href=""/groups"">Каналы</a></li>
                            <li class=""nav-item""><a class=""nav-link active"" href=""/users"">Пользователи</a></li>
                        </ul>
                    </div>
                </div>
            </nav>

            <div class=""container mt-4"">
                <div class=""d-flex justify-content-between align-items-center mb-4"">
                    <h1>Пользователи</h1>
                    <span class=""badge bg-primary"">Всего: " + users.TotalItemCount + @"</span>
                </div>
                
                <div class=""table-responsive"">
                    <table class=""table table-hover"">
                        <thead class=""table-light"">
                            <tr>
                                <th>ID</th>
                                <th>Имя пользователя</th>
                                <th>Имя</th>
                                <th>Фамилия</th>
                                <th>Сообщения</th>
                                <th>Действия</th>
                            </tr>
                        </thead>
                        <tbody>
    ");

    foreach (var user in users)
    {
        sb.Append($@"
            <tr>
                <td>{user.UserId}</td>
                <td>@{WebUtility.HtmlEncode(user.Username)}</td>
                <td>{WebUtility.HtmlEncode(user.FirstName)}</td>
                <td>{WebUtility.HtmlEncode(user.LastName)}</td>
                <td><span class=""badge bg-info"">{user.MessageCount}</span></td>
                <td>
                    <a href=""/users/{user.UserId}"" class=""btn btn-sm btn-primary"">
                        <i class=""bi bi-eye""></i> Просмотр
                    </a>
                </td>
            </tr>
        ");
    }

    sb.Append(@"
                        </tbody>
                    </table>
                </div>
    ");

    // Пагинация
    sb.Append(@"<nav class=""mt-4"">
        <ul class=""pagination justify-content-center"">");

    if (users.HasPreviousPage)
    {
        sb.Append($@"<li class=""page-item""><a class=""page-link"" href=""/users?page={users.PageNumber - 1}"">Назад</a></li>");
    }

    for (int i = 1; i <= users.PageCount; i++)
    {
        sb.Append($@"<li class=""page-item {(i == users.PageNumber ? "active" : "")}"">
            <a class=""page-link"" href=""/users?page={i}"">{i}</a>
        </li>");
    }

    if (users.HasNextPage)
    {
        sb.Append($@"<li class=""page-item""><a class=""page-link"" href=""/users?page={users.PageNumber + 1}"">Вперед</a></li>");
    }

    sb.Append(@"</ul></nav>");

    sb.Append(@"
                <div class=""mt-4"">
                    <a href=""/"" class=""btn btn-outline-secondary"">
                        <i class=""bi bi-arrow-left""></i> На главную
                    </a>
                </div>
            </div>

            <script src=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js""></script>
        </body>
        </html>
    ");

    return sb.ToString();
}

string GenerateUserDetailsPage(Bio user, List<TelegramMessage> messages, List<UserGroupActivityDto> groups)
{
    var sb = new StringBuilder();
    sb.Append($@"
        <!DOCTYPE html>
        <html lang=""ru"">
        <head>
            <meta charset=""UTF-8"">
            <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
            <title>Пользователь: {WebUtility.HtmlEncode(user.FirstName)} {WebUtility.HtmlEncode(user.LastName)}</title>
            <link href=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css"" rel=""stylesheet"">
            <link rel=""stylesheet"" href=""https://cdn.jsdelivr.net/npm/bootstrap-icons@1.10.0/font/bootstrap-icons.css"">
            <style>
                .message-preview {{ 
                    cursor: pointer; 
                    transition: background-color 0.2s;
                    max-width: 200px;
                    overflow: hidden;
                    text-overflow: ellipsis;
                    white-space: nowrap;
                }}
                .message-preview:hover {{ background-color: #f8f9fa; }}
                .full-message {{ white-space: pre-wrap; word-break: break-word; }}
            </style>
        </head>
        <body>
            <!-- Навигация (без изменений) -->
            
            <div class=""container mt-4"">
                <!-- Заголовок пользователя (без изменений) -->
                
                <div class=""row"">
                    <!-- Активность в группах (без изменений) -->
                    
                    <div class=""col-md-6"">
                        <div class=""card"">
                            <div class=""card-header bg-secondary text-white"">
                                <i class=""bi bi-chat-left-text""></i> Последние сообщения
                            </div>
                            <div class=""card-body p-0"">
                                <table class=""table table-hover mb-0"">
                                    <thead>
                                        <tr>
                                            <th>Дата</th>
                                            <th>Канал</th>
                                            <th>Сообщение</th>
                                        </tr>
                                    </thead>
                                    <tbody>
    ");

    foreach (var message in messages)
    {
        var preview = message.Text.Length > 50
            ? WebUtility.HtmlEncode(message.Text.Substring(0, 50)) + "..."
            : WebUtility.HtmlEncode(message.Text);

        sb.Append($@"
            <tr>
                <td>{message.Timestamp:dd.MM.yy HH:mm}</td>
                <td>
                    <a href=""/groups/{message.GroupId}"">
                        {WebUtility.HtmlEncode(message.Group?.GroupName ?? "Unknown")}
                    </a>
                </td>
                <td class=""message-preview"" 
                    data-bs-toggle=""modal"" 
                    data-bs-target=""#messageModal""
                    data-message-id=""{message.MessageId}""
                    data-full-text=""{WebUtility.HtmlEncode(message.Text)}"">
                    {preview}
                </td>
            </tr>
        ");
    }

    sb.Append(@"
                                    </tbody>
                                </table>
                            </div>
                        </div>
                    </div>
                </div>
                
                <!-- Кнопка назад (без изменений) -->
            </div>

            <!-- Модальное окно для полного текста (аналогичное группе) -->
            <div class=""modal fade"" id=""messageModal"" tabindex=""-1"">
                <div class=""modal-dialog modal-lg"">
                    <div class=""modal-content"">
                        <div class=""modal-header"">
                            <h5 class=""modal-title"">Полный текст сообщения</h5>
                            <button type=""button"" class=""btn-close"" data-bs-dismiss=""modal""></button>
                        </div>
                        <div class=""modal-body"">
                            <div class=""full-message"" id=""fullMessageText""></div>
                        </div>
                        <div class=""modal-footer"">
                            <button type=""button"" class=""btn btn-secondary"" data-bs-dismiss=""modal"">Закрыть</button>
                        </div>
                    </div>
                </div>
            </div>

            <script src=""https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/js/bootstrap.bundle.min.js""></script>
            <script>
                // Тот же скрипт что и для группы
                document.addEventListener('DOMContentLoaded', function() {
                    const messageModal = document.getElementById('messageModal');
                    
                    messageModal.addEventListener('show.bs.modal', function(event) {
                        const trigger = event.relatedTarget;
                        const fullText = trigger.getAttribute('data-full-text');
                        const messageId = trigger.getAttribute('data-message-id');
                        
                        document.getElementById('fullMessageText').textContent = fullText;
                        document.querySelector('.modal-title').textContent = 
                            `Сообщение #${messageId}`;
                    });
                });
            </script>
        </body>
        </html>
    ");

    return sb.ToString();
}