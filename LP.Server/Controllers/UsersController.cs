using LP.Common;
using LP.Entity;
using LP.Server.DTO;
using LP.Server.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Internal;
using Microsoft.Extensions.Caching.Distributed;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace LP.Server.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class UsersController(
        ApplicationContext context, 
        IAuthService authService,
        IWebHostEnvironment env,
        Services.LocalAIService aiService) : BaseAuthController(context)
    {
        private readonly ApplicationContext _context = context;
        private readonly IAuthService _authService = authService;
        private readonly IWebHostEnvironment _env = env;
        private readonly Services.LocalAIService _aiService = aiService;

        // GET: Users
        [AllowAnonymous]
        [HttpGet("cookies")]
        public async Task<IActionResult> Cookies()
        {
            // If authenticated via cookie, prefer claim
            var userId = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!string.IsNullOrEmpty(userId))
                return Ok(new { userId });

            // fallback to reading a non-HttpOnly cookie (if you set one)
            if (Request.Cookies.TryGetValue("UserId", out var cookieUserId) && !string.IsNullOrEmpty(cookieUserId))
                return Ok(new { userId = cookieUserId });

            return Ok(new { userId = string.Empty });
        }

        [Authorize]
        [HttpGet("view")]
        public async Task<IActionResult> View([FromQuery] Guid id)
        {
            var user = await _context.Users
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new { x.Id, x.Caption, x.Sex, x.IsPaused, x.Birthday })
                .FirstOrDefaultAsync();

            if (user == null)
            {
                return NotFound();
            }

            var profile = await _context.Profiles
                .AsNoTracking()
                .Where(p => p.UserId == id)
                .Select(p => new
                {
                    p.Description,
                    p.Weight,
                    p.Height,
                    p.AgeFrom,
                    p.AgeTo,
                    p.Aim,
                    p.SendEmail,
                    p.WithPhoto,
                    p.WithEmail,
                    p.WithLikes,
                    p.CityId
                })
                .FirstOrDefaultAsync();

            string? cityName = null;
            if (profile != null && profile.CityId != Guid.Empty)
            {
                cityName = await _context.Cities
                    .AsNoTracking()
                    .Where(c => c.Id == profile.CityId)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
            }

            var interests = await _context.UserInterests
                .AsNoTracking()
                .Where(ui => ui.User.Id == id)
                .OrderBy(ui => ui.Order)
                .Select(ui => new
                {
                    ui.Interest.Id,
                    ui.Interest.Name,
                    ui.Interest.Path,
                    ui.Interest.Group
                })
                .ToListAsync();

            int? compatibility = null;
            var currentUserId = UserId;
            if (currentUserId != Guid.Empty && id != currentUserId)
            {
                var currentDescription = await _context.Profiles
                    .AsNoTracking()
                    .Where(p => p.UserId == currentUserId)
                    .Select(p => p.Description)
                    .FirstOrDefaultAsync();

                var currentBirthday = await _context.Users
                    .AsNoTracking()
                    .Where(x => x.Id == currentUserId)
                    .Select(x => (DateOnly?)x.Birthday)
                    .FirstOrDefaultAsync();

                var currentInterests = await _context.UserInterests
                    .AsNoTracking()
                    .Where(ui => ui.User.Id == currentUserId)
                    .Select(ui => new CompatibilityInterest(ui.Interest.Name, ui.Interest.Group))
                    .ToListAsync();

                compatibility = CompatibilityCalculator.Calculate(
                    currentInterests,
                    interests.Select(i => new CompatibilityInterest(i.Name, i.Group)).ToList(),
                    currentDescription,
                    profile?.Description,
                    currentBirthday,
                    user.Birthday);
            }

            var result = new
            {
                user.Id,
                user.Caption,
                user.Sex,
                user.IsPaused,
                user.Birthday,

                Description = profile?.Description,
                Weight = profile?.Weight,
                Height = profile?.Height,
                AgeFrom = profile?.AgeFrom,
                AgeTo = profile?.AgeTo,
                Aim = profile?.Aim,
                WithLikes = profile?.WithLikes ?? false,
                CityId = profile?.CityId,
                CityName = cityName,

                Interests = interests,
                Compatibility = compatibility
            };

            return Ok(result);
        }

        [HttpGet("info")]
        [Authorize]
        public async Task<IActionResult> Details()
        {
            //Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] /info STARTED");
            var user = await _context.Users
                .AsNoTracking()
                .Where(x => x.Id == UserId)
                .Select(x => new
                {
                    x.Id,
                    x.Email,
                    x.Caption,
                    x.Sex,
                    x.IsPaused,
                    x.Provider,
                    x.Birthday,
                    HasPassword = x.PasswordHash != null && x.PasswordHash.Length > 0
                })
                .FirstOrDefaultAsync();

            if (user == null)
            {
                return NotFound();
            }

            var profile = await _context.Profiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == UserId);

            // Создаем профиль если отсутствует (ленивая инициализация)
            if (profile == null)
            {
                var newProfile = new Profile
                {
                    UserId = UserId,
                    Description = "",
                    Weight = 80,
                    Height = 180,
                    AgeFrom = 18,
                    AgeTo = 80,
                    SendEmail = true,
                    SendTelegram = true,
                    SendBrowserNotifications = false,
                    WithPhoto = true,
                    WithEmail = true,
                    WithLikes = false,
                    Aim = Aim.aimLater,
                    CityId = default
                };

                _context.Profiles.Add(newProfile);
                await _context.SaveChangesAsync();

                profile = newProfile;
            }

            string? townName = null;
            if (profile.CityId != Guid.Empty)
            {
                townName = await _context.Cities
                    .AsNoTracking()
                    .Where(c => c.Id == profile.CityId)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
            }

            var interests = await _context.UserInterests
                .AsNoTracking()
                .Where(ui => ui.User.Id == UserId)
                .OrderBy(ui => ui.Order)
                .Select(ui => new
                {
                    ui.Interest.Id,
                    ui.Interest.Name,
                    ui.Interest.Path,
                    ui.Interest.Group
                })
                .ToListAsync();

            var isConfirmed = await _context.EmailConfirmations
                .AsNoTracking()
                .AnyAsync(ec => ec.UserId == UserId && ec.IsConfirmed);

            var birthday = user.Birthday == default
                ? DateOnly.FromDateTime(DateTime.Now.AddYears(-20))
                : user.Birthday;

            var result = new
            {
                Id = user.Id,
                Email = user.Email,
                Caption = user.Caption,
                Sex = user.Sex,
                IsPaused = user.IsPaused,
                Provider = user.Provider,
                RequiresEmail = user.HasPassword,
                IsConfirmed = isConfirmed,
                Birthday = birthday,
                Description = profile.Description,
                Weight = profile.Weight,
                Height = profile.Height,
                AgeFrom = profile.AgeFrom,
                AgeTo = profile.AgeTo,
                townId = profile.CityId,
                townName = townName ?? "",
                Aim = profile.Aim,
                SendEmail = profile.SendEmail,
                SendTelegram = profile.SendTelegram,
                SendBrowserNotifications = profile.SendBrowserNotifications,
                WithPhoto = profile.WithPhoto,
                WithEmail = profile.WithEmail,
                WithLikes = profile.WithLikes,
                interests = interests
            };

            //Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] /info COMPLETED: {System.Text.Json.JsonSerializer.Serialize(result)}");

            return Ok(result);
        }

        // GET: Users/Create
        //public IActionResult Create()
        //{
        //    return NotFound();
        //}

        // POST: Users/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Caption,Birthday,Sex,Id")] User user)
        {
            if (ModelState.IsValid)
            {
                user.Id = Guid.NewGuid();
                _context.Add(user);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return NotFound();
        }

        [HttpPost("pause")]
        //[ValidateAntiForgeryToken]
        [Authorize]
        public async Task<IActionResult> Pause()
        {
            var user = await _context.Users.FindAsync(UserId);
            if (user != null)
            {
                user.IsPaused = !user.IsPaused;
                _context.Users.Update(user);
            }

            await _context.SaveChangesAsync();
            return Ok();
        }


        public class DeleteAccountRequest
        {
            public bool Confirm { get; set; }
        }

        [HttpPost("delete-account")]
        [Authorize]
        public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountRequest request)
        {
            if (request?.Confirm != true)
            {
                return BadRequest(new ResponseDto { Result = false, Message = "Подтвердите удаление аккаунта" });
            }

            var userId = UserId;
            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                return NotFound(new ResponseDto { Result = false, Message = "Пользователь не найден" });
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                try
                {
                // Фото: удаляем файлы с диска
                var userDir = Path.Combine(_env.ContentRootPath, "..", "img", userId.ToString());
                if (Directory.Exists(userDir))
                {
                    Directory.Delete(userDir, true);
                }

                // Чаты и сообщения пользователя
                var chatIds = await _context.Chats
                    .Where(c => c.Owner == userId || c.UserId == userId)
                    .Select(c => c.Id)
                    .ToListAsync();

                if (chatIds.Count > 0)
                {
                    await _context.Messages.Where(m => chatIds.Contains(m.ChatId)).ExecuteDeleteAsync();
                    await _context.Chats.Where(c => chatIds.Contains(c.Id)).ExecuteDeleteAsync();
                }

                await _context.Messages.Where(m => m.UserId == userId).ExecuteDeleteAsync();
                await _context.Votes.Where(v => v.Owner == userId || v.Like == userId).ExecuteDeleteAsync();
                await _context.Rejects.Where(r => r.Owner == userId || r.UserId == userId).ExecuteDeleteAsync();
                await _context.UserInterests.Where(ui => EF.Property<Guid>(ui, "UserId") == userId).ExecuteDeleteAsync();
                await _context.UserQuestions.Where(uq => EF.Property<Guid>(uq, "UserId") == userId).ExecuteDeleteAsync();
                await _context.Photos.Where(p => EF.Property<Guid>(p, "UserId") == userId).ExecuteDeleteAsync();
                await _context.PhotoMain.Where(p => EF.Property<Guid>(p, "UserId") == userId).ExecuteDeleteAsync();
                await _context.Profiles.Where(p => p.UserId == userId).ExecuteDeleteAsync();
                await _context.EmailConfirmations.Where(ec => ec.UserId == userId).ExecuteDeleteAsync();
                await _context.PasswordResetTokens.Where(pr => pr.UserId == userId).ExecuteDeleteAsync();

                // Connectity имеет shadow FK UserId без cascade
                await _context.Database.ExecuteSqlRawAsync(
                    "DELETE FROM [Connectity] WHERE [UserId] = {0}", userId);

                await _context.Users.Where(u => u.Id == userId).ExecuteDeleteAsync();

                await tx.CommitAsync();
            }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            });

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            Response.Cookies.Delete("UserId", new CookieOptions
            {
                Path = "/",
                Secure = true,
                HttpOnly = true,
                SameSite = SameSiteMode.Lax
            });
            Response.Cookies.Delete("auth", new CookieOptions
            {
                Path = "/",
                Secure = true,
                HttpOnly = true,
                SameSite = SameSiteMode.Lax
            });
            HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

            return Ok(new ResponseDto { Result = true, Message = "Аккаунт удалён" });
        }

        [Authorize]
        [HttpGet("profile-analysis/{id:guid}")]
        public async Task<IActionResult> ProfileAnalysis(Guid id, CancellationToken ct)
        {
            if (id == Guid.Empty) return BadRequest(new { message = "Некорректный пользователь" });

            var user = await _context.Users
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new { x.Id, x.Caption, x.Sex, x.Birthday, x.IsPaused })
                .FirstOrDefaultAsync(ct);

            if (user == null || user.IsPaused) return NotFound(new { message = "Профиль не найден" });

            if (user.Id != UserId)
            {
                var isBlocked = await _context.IsBlockedEitherWayAsync(UserId, user.Id);
                if (isBlocked) return NotFound(new { message = "Профиль не найден" });
            }

            var profile = await _context.Profiles
                .AsNoTracking()
                .Where(p => p.UserId == id)
                .Select(p => new { p.Description, p.Aim, p.AgeFrom, p.AgeTo })
                .FirstOrDefaultAsync(ct);

            var interests = await _context.UserInterests
                .AsNoTracking()
                .Where(ui => ui.User.Id == id)
                .OrderBy(ui => ui.Order)
                .Select(ui => ui.Interest.Name)
                .Take(20)
                .ToListAsync(ct);

            var questions = await _context.UserQuestions
                .AsNoTracking()
                .Where(q => q.User.Id == id && q.Question != null && q.Question != "")
                .OrderBy(q => q.Order)
                .Select(q => q.Question)
                .Take(10)
                .ToListAsync(ct);

            int? age = null;
            if (user.Birthday != default)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var a = today.Year - user.Birthday.Year;
                if (user.Birthday > today.AddYears(-a)) a--;
                age = a;
            }
            var sex = user.Sex switch
            {
                true => "женщина",
                false => "мужчина",
                _ => "не указан"
            };

            var aim = profile?.Aim switch
            {
                Aim.aimSerios => "серьёзные отношения",
                Aim.aimFree => "общение без обязательств",
                Aim.aimLater => "пока присматривается",
                _ => "не указано"
            };

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Имя: {user.Caption}");
            sb.AppendLine($"Пол: {sex}");
            if (age.HasValue) sb.AppendLine($"Возраст: {age.Value}");
            sb.AppendLine($"Цель знакомства: {aim}");
            if (profile != null)
            {
                sb.AppendLine($"Предпочтительный возраст: {profile.AgeFrom}-{profile.AgeTo}");
            }
            if (!string.IsNullOrWhiteSpace(profile?.Description))
            {
                sb.AppendLine("О себе:");
                sb.AppendLine(profile.Description.Trim());
            }
            if (interests.Count > 0)
            {
                sb.AppendLine("Интересы: " + string.Join(", ", interests));
            }
            if (questions.Count > 0)
            {
                sb.AppendLine("Вопросы анкеты:");
                foreach (var q in questions)
                {
                    sb.AppendLine("- " + q.Trim());
                }
            }

            var result = await _aiService.AnalyzeProfileAsync(sb.ToString(), ct);
            return Ok(result);
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginModel model)
        {
            // Validate credentials here (e.g., check database)
            var token = _authService.Authenticate(model.Username, model.Password);
            return Ok(new { token });
        }

        [HttpPost("save")]
        [Authorize]
        public async Task<IActionResult> Save([FromBody] JsonElement model)
        {
            var user = await _context.Users.FindAsync(UserId);
            if (user == null) return BadRequest();
            var profile = await _context.Profiles.FirstOrDefaultAsync(x=>x.UserId == UserId);
            
            if (user != null)
            {
                var email = model.TryGetProperty("Email", out var emailProp)
                    && emailProp.ValueKind == JsonValueKind.String
                        ? emailProp.GetString()
                        : null;
                email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();

                // Для аккаунта с паролем email — это логин. Если его удалить,
                // пользователь не сможет войти и восстановить пароль.
                if (email is null && user.PasswordHash is { Length: > 0 })
                {
                    return BadRequest(new ResponseDto
                    {
                        Result = false,
                        Message = "Email нельзя удалить: он используется для входа в аккаунт"
                    });
                }

                if (email is not null)
                {
                    var normalizedEmail = email.ToLowerInvariant();
                    var emailTaken = await _context.Users.AnyAsync(u =>
                        u.Id != UserId &&
                        u.Email != null &&
                        u.Email.ToLower() == normalizedEmail);

                    if (emailTaken)
                    {
                        return Conflict(new ResponseDto
                        {
                            Result = false,
                            Message = "Этот email уже используется другим аккаунтом"
                        });
                    }
                }

                // При смене email старое подтверждение больше недействительно.
                if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    await _context.EmailConfirmations
                        .Where(ec => ec.UserId == UserId)
                        .ExecuteDeleteAsync();
                }

                user.Email = email;
                user.Caption = model.GetProperty("Caption").ToString();
                user.Sex = model.GetProperty("Sex").ToString().ToBool();
                user.Birthday = DateOnly.FromDateTime(model.GetProperty("Birthday").GetDateTime());
                _context.Users.Update(user);
            }

            if (profile == null)
            {
                // Создать новый профиль
                profile = new Profile()
                {
                    UserId = UserId
                };
                _context.Profiles.Add(profile);
            }

            profile.Description = model.GetProperty("Description").ToString();
            profile.Weight = model.GetProperty("Weight").GetInt16();
            profile.Height = model.GetProperty("Height").GetInt16();
            profile.AgeFrom = model.GetProperty("AgeFrom").GetInt16();
            profile.AgeTo = model.GetProperty("AgeTo").GetInt16();
            profile.SendEmail = model.GetProperty("SendEmail").GetBoolean();
            profile.SendTelegram = model.GetProperty("SendTelegram").GetBoolean();
            profile.SendBrowserNotifications = model.TryGetProperty("SendBrowserNotifications", out var browserNotifications)
                && browserNotifications.ValueKind == JsonValueKind.True;
            profile.WithPhoto = model.GetProperty("WithPhoto").GetBoolean();
            profile.WithEmail = model.GetProperty("WithEmail").GetBoolean();
            profile.WithLikes = model.GetProperty("WithLikes").GetBoolean();
            profile.Aim = Enum.Parse<Aim>(model.GetProperty("Aim").GetString());

            // Город приходит объектом TownName { id, name }. Если его нет —
            // пробуем запасное поле Town, чтобы не ронять сохранение.
            if (model.TryGetProperty("TownName", out var townProp) &&
                townProp.ValueKind == JsonValueKind.Object &&
                townProp.TryGetProperty("id", out var townIdProp) &&
                townIdProp.TryGetGuid(out var parsedTownId))
            {
                profile.CityId = parsedTownId;
            }
            else if (model.TryGetProperty("Town", out var townFallback) &&
                     townFallback.ValueKind == JsonValueKind.String &&
                     Guid.TryParse(townFallback.GetString(), out var fallbackTownId))
            {
                profile.CityId = fallbackTownId;
            }

            // Delete all interests
            await _context.UserInterests
                .Where(p => p.User.Id == UserId)
                .ExecuteDeleteAsync();

            var selectedInterestIds = new List<Guid>();
            foreach (var item in model.GetProperty("interests").EnumerateArray())
            {
                if (!item.TryGetProperty("selected", out var selectedProp) || !selectedProp.GetBoolean())
                    continue;
                selectedInterestIds.Add(item.GetProperty("id").GetGuid());
            }

            if (selectedInterestIds.Count > 0)
            {
                var interestsById = await _context.Interests
                    .Where(i => selectedInterestIds.Contains(i.Id))
                    .ToDictionaryAsync(i => i.Id);

                foreach (var id in selectedInterestIds)
                {
                    if (!interestsById.TryGetValue(id, out var interest))
                        continue;

                    _context.UserInterests.Add(new UserInterest
                    {
                        Id = Guid.NewGuid(),
                        User = user,
                        Interest = interest
                    });
                }
            }

            await _context.UserQuestions
                .Where(p => p.User.Id == UserId)
                .ExecuteDeleteAsync();
            foreach (var item in model.GetProperty("questions").EnumerateArray())
            {
                var questionId = item.GetProperty("id").GetGuid();
                var qname = item.GetProperty("question").GetString();
                var order = item.TryGetProperty("order", out var orderProp) ? orderProp.GetInt32() : 0;
                var question = new UserQuestion() { Id = questionId, User = user, Question = qname, Order = order};
                _context.UserQuestions.Add(question);
            }

            await _context.SaveChangesAsync();

            // Validate credentials here (e.g., check database)
            //var token = _authService.Authenticate(model.Username, model.Password);
            return Ok(new ResponseDto {Result = true, Message = "данные сохранены"});
        }

        private static readonly string[] FemaleNames = {
            "Алевтина","Александра","Алёна","Алина","Алла","Анастасия","Ангелина","Анжела","Анжелика","Анна","Антонида","Антонина","Анфиса","Арина","Валентина","Валерия","Варвара","Василиса","Вера","Вероника","Виктория","Галина","Дарья","Евгения","Екатерина","Елена","Елизавета","Жанна","Зинаида","Зоя","Ирина","Кира","Клавдия","Ксения","Лариса","Лидия","Любовь","Людмила","Маргарита","Марина","Мария","Надежда","Наталья","Нина","Оксана","Ольга","Раиса","Регина","Римма","Светлана","София","Таисия","Тамара","Татьяна","Ульяна","Юлия"
        };

        private static readonly string[] MaleNames = {
            "Александр","Алексей","Альберт","Анатолий","Андрей","Антон","Аркадий","Арсений","Артём","Артем Шабашов","Борис","Вадим","Валентин","Валерий","Василий","Виктор","Виталий","Владимир","Владислав","Вячеслав","Геннадий","Георгий","Герман","Григорий","Даниил","Даниил Кнешус","Денис","Дмитрий","Евгений","Егор","Иван","Игнатий","Игорь","Илья","Колян 🚜","Константин","Лаврентий","Леонид","Лука","Макар","Максим","Матвей","Михаил","Никита","Николай","Николай Шатров","Олег","Роман","Семён","Сергей","Станислав","Степан","Фёдор","Эдуард","Юрий","Ярослав"
        };

        private static string GetRandomNameForSex(bool? sex)
        {
            var random = new Random();
            // В текущей логике: Sex == false => мужское имя, Sex == true => женское имя
            if (sex == false)
            {
                return MaleNames[random.Next(MaleNames.Length)];
            }

            return FemaleNames[random.Next(FemaleNames.Length)];
        }

        [AllowAnonymous]
        [HttpPost("update-sex/{id}")]
        public async Task<IActionResult> UpdateSex(Guid id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();

            // null (у старых пользователей) трактуем как false, иначе !null снова даёт null.
            user.Sex = !(user.Sex ?? false);
            await _context.SaveChangesAsync();

            return Ok(new ResponseDto { Result = true, Message = "данные сохранены" });
        }

        [AllowAnonymous]
        [HttpPost("update-name/{id}")]
        public async Task<IActionResult> UpdateName(Guid id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();

            user.Caption = GetRandomNameForSex(user.Sex);
            await _context.SaveChangesAsync();

            return Ok(new ResponseDto { Result = true, Message = "данные сохранены" });
        }

        [HttpGet("rating/{userId}")]
        [AllowAnonymous] // или [Authorize] - по необходимости
        public async Task<IActionResult> GetUserRating(Guid userId)
        {
            try
            {
                if (!await _context.Users.AnyAsync(u => u.Id == userId)) return NotFound();
                var reviews = _context.ChatReviews.Where(r => r.RatedUserId == userId);
                var count = await reviews.CountAsync();
                var sum = await reviews.SumAsync(r => r.Rating);
                const double priorCount = 10;
                const double platformMean = 4.2;
                var bayesianRating = (priorCount * platformMean + sum) / (priorCount + count);
                return Ok(new { rating = Math.Round(bayesianRating * 2, 1) });
            }
            catch (Exception ex)
            {
                return StatusCode(500, "Internal server error");
            }
        }

        private bool UserExists(Guid id)
        {
            return _context.Users.Any(e => e.Id == id);
        }
    }
}
