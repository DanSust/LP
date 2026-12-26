using LP.Common;
using LP.Entity;
using LP.Entity.Store;
using LP.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Internal;
using NuGet.Protocol.Core.Types;
using System.ComponentModel;

namespace LP.Server.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class VotesController : BaseAuthController
    {
        private readonly IConfiguration _configuration;

        public VotesController(ApplicationContext context, IConfiguration configuration) : base(context)
        {
            _configuration = configuration;
        }

        [Authorize]
        [HttpPost("like/{id}")]
        public async Task<IActionResult> Like(Guid id)
        {
            // Пытаемся обновить существующую запись (0 или 1)
            var updated = await _context.Votes
                .Where(v => v.Owner == UserId && v.Like == id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(v => v.IsLike, true)
                    .SetProperty(v => v.IsReject, false)
                    .SetProperty(v => v.IsViewed, false)
                    .SetProperty(v => v.Added, DateTime.UtcNow));

            if (updated == 0)
            {
                // Записи не было — создаём новую
                _context.Votes.Add(new Vote
                {
                    Owner = UserId,
                    Like = id,
                    IsLike = true,
                    IsReject = false,
                    IsViewed = false,
                    Added = DateTime.UtcNow
                });

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
                {
                    // Race condition: другой поток уже создал — обновляем
                    await _context.Votes
                        .Where(v => v.Owner == UserId && v.Like == id)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(v => v.IsLike, true)
                            .SetProperty(v => v.IsReject, false)
                            .SetProperty(v => v.IsViewed, false)
                            .SetProperty(v => v.Added, DateTime.UtcNow));
                }
            }

            // Сообщаем клиенту, что лайк стал взаимным: он покажет splash
            // «У вас есть пара» с кнопкой перехода в чат.
            var isMutual = await _context.Votes
                .AsNoTracking()
                .AnyAsync(v =>
                    v.Owner == id &&
                    v.Like == UserId &&
                    v.IsLike &&
                    !v.IsReject);

            // Диалог считается начатым сразу после создания чата —
            // даже если в нём ещё нет ни одного сообщения.
            var hasChat = await _context.Chats
                .AsNoTracking()
                .AnyAsync(c =>
                    (c.Owner == UserId && c.UserId == id) ||
                    (c.Owner == id && c.UserId == UserId));

            // Чат уже создан — splash «У вас есть пара» не нужен, даже если лайки взаимные.
            return Ok(new { message = "OK", isMutual = isMutual && !hasChat });
        }

        [Authorize]
        [HttpPost("dislike/{id}")]
        public async Task<IActionResult> Dislike(Guid id)
        {
            var updated = await _context.Votes
                .Where(v => v.Owner == UserId && v.Like == id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(v => v.IsLike, false)
                    .SetProperty(v => v.IsReject, true)
                    .SetProperty(v => v.IsViewed, false)
                    .SetProperty(v => v.Added, DateTime.UtcNow));

            if (updated == 0)
            {
                _context.Votes.Add(new Vote
                {
                    Owner = UserId,
                    Like = id,
                    IsLike = false,
                    IsReject = true,
                    IsViewed = false,
                    Added = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
            }

            return Ok(new { message = "OK" });
        }

        [Authorize]
        [HttpPost("viewed/{id}")]
        public async Task<IActionResult> Viewed(Guid id)
        {
            // Для viewed логика немного другая — не сбрасываем like/reject
            var updated = await _context.Votes
                .Where(v => v.Owner == UserId && v.Like == id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(v => v.IsViewed, true)
                    .SetProperty(v => v.Added, DateTime.UtcNow));

            if (updated == 0)
            {
                _context.Votes.Add(new Vote
                {
                    Owner = UserId,
                    Like = id,
                    IsLike = false,  // viewed ≠ like
                    IsReject = false,
                    IsViewed = true,
                    Added = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
            }

            return Ok(new { message = "OK" });
        }

        private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
            ex.InnerException is SqlException sqlEx &&
            (sqlEx.Number == 2601 || sqlEx.Number == 2627); // SQL Server unique constraint codes

        /// <summary>
        /// Возрастной диапазон для ленты /vote: настройки анкеты пользователя
        /// и, если они есть, более узкий диапазон из фильтров /search.
        /// </summary>
        private static (int From, int To) NormalizeAgeRange(
            int? requestedMin,
            int? requestedMax,
            int? profileMin,
            int? profileMax)
        {
            var from = Math.Clamp(profileMin ?? 18, 18, 100);
            var to = Math.Clamp(profileMax ?? 100, 18, 100);
            if (to < from)
            {
                (from, to) = (to, from);
            }

            if (requestedMin.HasValue)
            {
                from = Math.Max(from, Math.Clamp(requestedMin.Value, 18, 100));
            }

            if (requestedMax.HasValue)
            {
                to = Math.Min(to, Math.Clamp(requestedMax.Value, 18, 100));
            }

            return (from, to);
        }

        //[Authorize]
        //[HttpPost("favorite/{id}")]
        //public async Task<IActionResult> Favorite(Guid id)
        //{
        //    var vote = new Vote
        //    {
        //        Owner = UserId,
        //        Like = id,
        //        Favorite = true,
        //        Added = DateTime.Now
        //    };

        //    try
        //    {
        //        _context.Votes.Add(vote);
        //        await _context.SaveChangesAsync();
        //        return Ok(new { message = "Избранный добавлен" });
        //    }
        //    catch (Exception ex)
        //    {
        //        return Conflict(new { message = ex.Message });
        //    }
        //}

        private class MatchDto
        {
            public Guid UserId { get; set; }
            public Guid MatchedUserId { get; set; }
            public string MatchType { get; set; } = null!;
            public DateTime? LikeDate { get; set; }
        }

        private async Task<List<MatchDto>> GetFilteredMatches(Guid userId, string? category, HashSet<Guid> hiddenMatchIds)
        {
            var allMatches = await _context.Database
                .SqlQueryRaw<MatchDto>("SELECT * FROM dbo.GetUserMatches({0}, {1}) ORDER BY LikeDate DESC", userId, category)
                .ToListAsync();

            if (hiddenMatchIds.Count > 0)
                allMatches = allMatches.Where(m => !hiddenMatchIds.Contains(m.UserId)).ToList();

            if (allMatches.Count > 0)
            {
                var targetIdsForFilter = allMatches.Select(m => m.UserId).Distinct().ToList();
                var myVotes = await _context.Votes
                    .AsNoTracking()
                    .Where(v => v.Owner == userId && targetIdsForFilter.Contains(v.Like))
                    .Select(v => new { v.Like, v.IsLike, v.IsReject, v.IsViewed })
                    .ToListAsync();
                var myVoteByTarget = myVotes.ToDictionary(v => v.Like);

                allMatches = allMatches.Where(m =>
                {
                    myVoteByTarget.TryGetValue(m.UserId, out var myVote);

                    return m.MatchType switch
                    {
                        "viewed" => myVote == null || (!myVote.IsLike && !myVote.IsReject),
                        "likesMe" => myVote == null || (!myVote.IsLike && !myVote.IsReject),
                        "mutual" => myVote != null && myVote.IsLike && !myVote.IsReject,
                        "iLike" => myVote != null && myVote.IsLike && !myVote.IsReject,
                        _ => true
                    };
                }).ToList();
            }

            return allMatches;
        }

        [Authorize]
        [HttpGet("match")]
        public async Task<IActionResult> GetMatches(
            [FromQuery] string? category = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var userId = UserId;

            if (page < 1) page = 1;
            if (pageSize < 1 || pageSize > 100) pageSize = 20;

            List<MatchDto> allMatches;
            HashSet<Guid> hiddenMatchIds;
            try
            {
                hiddenMatchIds = (await _context.HiddenUserIds(userId).ToListAsync()).ToHashSet();
                allMatches = await GetFilteredMatches(userId, category, hiddenMatchIds);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Ошибка загрузки: " + ex.Message });
            }

            var counts = new Dictionary<string, int>();
            foreach (var c in new[] { "mutual", "likesMe", "viewed" })
            {
                if (string.Equals(c, category, StringComparison.OrdinalIgnoreCase))
                {
                    counts[c] = allMatches.Count;
                }
                else
                {
                    try { counts[c] = (await GetFilteredMatches(userId, c, hiddenMatchIds)).Count; }
                    catch { counts[c] = 0; }
                }
            }

            var totalCount = allMatches.Count;

            if (totalCount == 0)
                return Ok(new { items = Array.Empty<object>(), counts });

            // Пагинация в памяти
            var pagedMatches = allMatches
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            var targetIds = pagedMatches.Select(m => m.UserId).ToList();

            // Загружаем данные пользователей
            var users = await _context.Users
                .Where(u => targetIds.Contains(u.Id))
                .Select(u => new
                {
                    u.Id,
                    u.Caption,
                    u.Birthday,
                    PhotoId = _context.PhotoMain
                        .Where(pm => pm.User.Id == u.Id)
                        .Select(pm => pm.PhotoId)
                        .FirstOrDefault(),
                    Interests = _context.UserInterests
                        .Where(ui => ui.User.Id == u.Id)
                        .Select(ui => ui.Interest.Name)
                        .ToList()
                })
                .ToDictionaryAsync(u => u.Id);

            var today = DateOnly.FromDateTime(DateTime.Now);

            var result = pagedMatches.Select(m =>
            {
                var user = users.GetValueOrDefault(m.UserId);
                return new
                {
                    photoId = user?.PhotoId != Guid.Empty ? user?.PhotoId.ToString() : null,
                    userId = m.UserId,
                    category = m.MatchType,
                    name = user?.Caption,
                    age = user?.Birthday != null
                        ? today.Year - user.Birthday.Year - (today.DayOfYear < user.Birthday.DayOfYear ? 1 : 0)
                        : 0,
                    //interests = user?.Interests ?? new List<string>()
                };
            }).ToList();

            return Ok(new { items = result, counts });
        }
        [HttpGet("list")]
        public async Task<IActionResult> GetVoteList(
            int count = 5,
            [FromQuery] int? ageMin = null,
            [FromQuery] int? ageMax = null,
            [FromQuery] Guid? firstUserId = null)
        {
            count = Math.Clamp(count, 1, 20);

            var userId = UserId;
            var user = userId == Guid.Empty
                ? null
                : await _context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);

            var currentUserProfileForAge = user == null
                ? null
                : await _context.Profiles.AsNoTracking()
                    .Where(p => p.UserId == userId)
                    .Select(p => new { p.AgeFrom, p.AgeTo })
                    .FirstOrDefaultAsync();

            var ageRange = NormalizeAgeRange(
                ageMin,
                ageMax,
                currentUserProfileForAge?.AgeFrom,
                currentUserProfileForAge?.AgeTo);

            var today = DateOnly.FromDateTime(DateTime.Now);
            var minBirthDate = today.AddYears(-ageRange.To);
            var maxBirthDate = today.AddYears(-ageRange.From);

            if (ageRange.To < ageRange.From)
            {
                return Ok(new List<object>());
            }

            // ---- Режим без авторизации ----
            if (user == null)
            {
                var queryN = _context.Users
                    .AsNoTracking()
                    .Where(x => x.Username != "admin"
                                && x.Birthday >= minBirthDate
                                && x.Birthday <= maxBirthDate);

                var firstIdN = firstUserId.HasValue && await queryN.AnyAsync(x => x.Id == firstUserId.Value)
                    ? firstUserId.Value
                    : (Guid?)null;
                var poolN = firstIdN.HasValue ? queryN.Where(x => x.Id != firstIdN.Value) : queryN;
                var randomCountN = firstIdN.HasValue ? Math.Max(0, count - 1) : count;

                var totalN = await poolN.CountAsync();
                if (totalN == 0 && !firstIdN.HasValue)
                    return Ok(new List<object>());

                var offsetN = randomCountN == 0 || totalN <= randomCountN
                    ? 0
                    : Random.Shared.Next(0, totalN - randomCountN + 1);
                var randomIdsN = randomCountN == 0
                    ? new List<Guid>()
                    : await poolN
                        .OrderBy(u => u.Id)
                        .Skip(offsetN)
                        .Take(randomCountN)
                        .Select(x => x.Id)
                        .ToListAsync();

                var selectedIdsN = firstIdN.HasValue
                    ? new List<Guid> { firstIdN.Value }.Concat(randomIdsN).ToList()
                    : randomIdsN;

                if (selectedIdsN.Count == 0)
                    return Ok(new List<object>());

                var orderN = selectedIdsN.Select((id, i) => new { id, i }).ToDictionary(x => x.id, x => x.i);
                var userDataN = (await _context.Users
                    .AsNoTracking()
                    .Where(u => selectedIdsN.Contains(u.Id))
                    .Select(u => new { u.Id, u.Caption, u.Sex, u.Birthday })
                    .ToListAsync())
                    .OrderBy(u => orderN[u.Id])
                    .ToList();

                var profilesN = await _context.Profiles
                    .AsNoTracking()
                    .Where(p => selectedIdsN.Contains(p.UserId))
                    .Select(p => new { p.UserId, p.CityId, p.Height, p.Weight, p.Description })
                    .ToListAsync();

                var profileByUserN = profilesN
                    .GroupBy(p => p.UserId)
                    .ToDictionary(g => g.Key, g => g.First());

                var cityIdsN = profileByUserN.Values
                    .Select(p => p.CityId)
                    .Where(id => id != Guid.Empty)
                    .Distinct()
                    .ToList();

                var citiesN = cityIdsN.Count == 0
                    ? new Dictionary<Guid, string>()
                    : await _context.Cities
                        .AsNoTracking()
                        .Where(c => cityIdsN.Contains(c.Id))
                        .Select(c => new { c.Id, c.Name })
                        .ToDictionaryAsync(c => c.Id, c => c.Name);

                var photosN = await _context.Photos
                    .AsNoTracking()
                    .Where(p => selectedIdsN.Contains(p.User.Id))
                    .Select(p => new { p.Id, p.Path, UserId = p.User.Id })
                    .ToListAsync();

                var interestsN = await _context.UserInterests
                    .AsNoTracking()
                    .Where(ui => selectedIdsN.Contains(ui.User.Id))
                    .Select(ui => new { UserId = ui.User.Id, ui.Interest.Id, ui.Interest.Name, ui.Interest.Path })
                    .ToListAsync();

                var resultN = userDataN.Select(u =>
                {
                    profileByUserN.TryGetValue(u.Id, out var profile);
                    string? city = null;
                    if (profile != null && profile.CityId != Guid.Empty)
                    {
                        citiesN.TryGetValue(profile.CityId, out city);
                    }

                    return new
                    {
                        Id = u.Id,
                        Name = u.Caption,
                        Sex = u.Sex,
                        City = city,
                        Birthday = u.Birthday,
                        Height = profile?.Height ?? 0,
                        Weight = profile?.Weight ?? 0,
                        Description = profile?.Description ?? string.Empty,
                        Photos = photosN.Where(p => p.UserId == u.Id).Select(p => new { p.Id, p.Path }).ToList(),
                        Interests = interestsN.Where(i => i.UserId == u.Id).Select(i => new { i.Id, i.Name, i.Path }).ToList(),
                        // Без авторизации некого сравнивать с анкетой.
                        Compatibility = (int?)null
                    };
                }).ToList();

                return Ok(resultN);
            }

            var currentUserProfile = await _context.Profiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId);

            var currentInterestRows = await _context.UserInterests
                .AsNoTracking()
                .Where(ui => ui.User.Id == userId)
                .Select(ui => new { ui.Interest.Name, ui.Interest.Group })
                .ToListAsync();

            var currentInterests = currentInterestRows
                .Select(i => new CompatibilityInterest(i.Name, i.Group))
                .ToList();

            var hiddenIds = await _context.HiddenUserIds(userId).ToListAsync();

            IQueryable<User> query = _context.Users
                .AsNoTracking()
                .Where(x => x.Username != "admin"
                            && x.Id != userId
                            && !hiddenIds.Contains(x.Id)
                            && x.IsPaused == false
                            && x.Sex != user.Sex
                            && x.Birthday >= minBirthDate
                            && x.Birthday <= maxBirthDate
                            && !_context.Votes.Any(v => v.Owner == userId && v.Like == x.Id));

            if (currentUserProfile?.WithPhoto == true)
            {
                query = query.Where(x => _context.Photos.Any(p => p.User.Id == x.Id));
            }

            var firstId = firstUserId.HasValue && await query.AnyAsync(x => x.Id == firstUserId.Value)
                ? firstUserId.Value
                : (Guid?)null;
            var pool = firstId.HasValue ? query.Where(x => x.Id != firstId.Value) : query;
            var randomCount = firstId.HasValue ? Math.Max(0, count - 1) : count;

            var total = await pool.CountAsync();
            if (total == 0 && !firstId.HasValue)
                return Ok(new List<object>());

            var offset = randomCount == 0 || total <= randomCount
                ? 0
                : Random.Shared.Next(0, total - randomCount + 1);
            var randomIds = randomCount == 0
                ? new List<Guid>()
                : await pool
                    .OrderBy(u => u.Id)
                    .Skip(offset)
                    .Take(randomCount)
                    .Select(x => x.Id)
                    .ToListAsync();

            var selectedIds = firstId.HasValue
                ? new List<Guid> { firstId.Value }.Concat(randomIds).ToList()
                : randomIds;

            if (selectedIds.Count == 0)
                return Ok(new List<object>());

            var order = selectedIds.Select((id, i) => new { id, i }).ToDictionary(x => x.id, x => x.i);
            var userData = (await _context.Users
                .AsNoTracking()
                .Where(u => selectedIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Caption, u.Sex, u.Birthday })
                .ToListAsync())
                .OrderBy(u => order[u.Id])
                .ToList();

            var profiles = await _context.Profiles
                .AsNoTracking()
                .Where(p => selectedIds.Contains(p.UserId))
                .Select(p => new { p.UserId, p.CityId, p.Height, p.Weight, p.Description })
                .ToListAsync();

            var profileByUser = profiles
                .GroupBy(p => p.UserId)
                .ToDictionary(g => g.Key, g => g.First());

            var cityIds = profileByUser.Values
                .Select(p => p.CityId)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var cities = cityIds.Count == 0
                ? new Dictionary<Guid, string>()
                : await _context.Cities
                    .AsNoTracking()
                    .Where(c => cityIds.Contains(c.Id))
                    .Select(c => new { c.Id, c.Name })
                    .ToDictionaryAsync(c => c.Id, c => c.Name);

            var photos = await _context.Photos
                .AsNoTracking()
                .Where(p => selectedIds.Contains(p.User.Id))
                .Select(p => new { p.Id, p.Path, UserId = p.User.Id })
                .ToListAsync();

            var interests = await _context.UserInterests
                .AsNoTracking()
                .Where(ui => selectedIds.Contains(ui.User.Id))
                .Select(ui => new
                {
                    UserId = ui.User.Id,
                    ui.Interest.Id,
                    ui.Interest.Name,
                    ui.Interest.Path,
                    ui.Interest.Group
                })
                .ToListAsync();

            var targetInterests = interests
                .GroupBy(i => i.UserId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(i => new CompatibilityInterest(i.Name, i.Group)).ToList());

            var result = userData.Select(u =>
            {
                profileByUser.TryGetValue(u.Id, out var profile);
                string? city = null;
                if (profile != null && profile.CityId != Guid.Empty)
                {
                    cities.TryGetValue(profile.CityId, out city);
                }

                return new
                {
                    Id = u.Id,
                    Name = u.Caption,
                    Sex = u.Sex,
                    City = city,
                    Birthday = u.Birthday,
                    Height = profile?.Height ?? 0,
                    Weight = profile?.Weight ?? 0,
                    Description = profile?.Description ?? string.Empty,
                    Photos = photos.Where(p => p.UserId == u.Id).Select(p => new { p.Id, p.Path }).ToList(),
                    Interests = interests.Where(i => i.UserId == u.Id).Select(i => new { i.Id, i.Name, i.Path }).ToList(),
                    Compatibility = CompatibilityCalculator.Calculate(
                        currentInterests,
                        targetInterests.TryGetValue(u.Id, out var ui) ? ui : [],
                        currentUserProfile?.Description,
                        profile?.Description,
                        user.Birthday,
                        u.Birthday)
                };
            }).ToList();

            return Ok(result);
        }

        public class SearchFilters
        {
            public int AgeMin { get; set; } = 18;
            public int AgeMax { get; set; } = 80;
            public string? CityId { get; set; }
            public bool UseGeolocation { get; set; }
            public double? Latitude { get; set; }
            public double? Longitude { get; set; }
            public int RadiusKm { get; set; } = 50;
            public bool OnlySharedInterests { get; set; }
            public int Page { get; set; } = 1;
            public int PageSize { get; set; } = 20;
            public Guid SortGuid { get; set; }
        }

        [Authorize]
        [HttpPost("search")]
        public async Task<IActionResult> Search([FromBody] SearchFilters filters)
        {
            try
            {
                var userId = UserId;
                var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);

                if (user == null)
                    return Unauthorized();

                // Скрываем заблокированных и тех, на кого пожаловались как на спам.
                var hiddenIds = await _context.HiddenUserIds(userId).ToListAsync();

                // Интересы текущего пользователя для фильтра «Только с общими интересами».
                var myInterestIds = filters.OnlySharedInterests
                    ? await _context.UserInterests
                        .AsNoTracking()
                        .Where(ui => ui.User.Id == userId)
                        .Select(ui => ui.Interest.Id)
                        .ToListAsync()
                    : new List<Guid>();

                // Вычисляем даты для фильтра по возрасту
                var today = DateOnly.FromDateTime(DateTime.Now);
                var minBirthDate = today.AddYears(-filters.AgeMax);
                var maxBirthDate = today.AddYears(-filters.AgeMin);

                // Коэффициент: градусы в км
                const double KmPerDegree = 111.0;

                // Для расстояния используем точную геолокацию, если она передана.
                // Иначе берём координаты выбранного города или города профиля пользователя.
                double? originLatitude = null;
                double? originLongitude = null;
                if (filters.UseGeolocation && filters.Latitude.HasValue && filters.Longitude.HasValue)
                {
                    originLatitude = filters.Latitude.Value;
                    originLongitude = filters.Longitude.Value;
                }
                else
                {
                    var originCityId = Guid.TryParse(filters.CityId, out var selectedCityId)
                        ? selectedCityId
                        : await _context.Profiles
                            .AsNoTracking()
                            .Where(p => p.UserId == userId)
                            .Select(p => p.CityId)
                            .FirstOrDefaultAsync();

                    if (originCityId != Guid.Empty)
                    {
                        var originCity = await _context.Cities
                            .AsNoTracking()
                            .Where(c => c.Id == originCityId)
                            .Select(c => new { c.Latitude, c.Longitude })
                            .FirstOrDefaultAsync();

                        if (originCity != null)
                        {
                            originLatitude = (double)originCity.Latitude;
                            originLongitude = (double)originCity.Longitude;
                        }
                    }
                }

                // Пагинация
                var maxResults = _configuration.GetValue<int>("Search:MaxResults", 12);
                if (maxResults <= 0) maxResults = 12;

                var page = filters.Page < 1 ? 1 : filters.Page;
                var pageSize = filters.PageSize < 1 ? 1 : filters.PageSize;

                var skip = (page - 1) * pageSize;
                var remaining = maxResults - skip;
                if (remaining <= 0)
                {
                    return Ok(Array.Empty<object>());
                }

                var take = Math.Min(pageSize, remaining);

                // Если геолокация — считаем границы квадрата для грубого фильтра
                double? minLat = null, maxLat = null, minLon = null, maxLon = null;

                if (filters.UseGeolocation && originLatitude.HasValue && originLongitude.HasValue)
                {
                    var delta = filters.RadiusKm / KmPerDegree;
                    minLat = originLatitude.Value - delta;
                    maxLat = originLatitude.Value + delta;
                    minLon = originLongitude.Value - delta;
                    maxLon = originLongitude.Value + delta;
                }

                var query = _context.Users
                    .AsNoTracking()
                    .Where(u => u.Id != userId
                                && u.Username != "admin"
                                && !hiddenIds.Contains(u.Id)
                                && u.Birthday >= minBirthDate
                                && u.Birthday <= maxBirthDate
                                && u.Sex != user.Sex)
                    .Join(_context.Profiles,
                        u => u.Id,
                        p => p.UserId,
                        (u, p) => new { User = u, Profile = p })
                    .Join(_context.Cities,
                        up => up.Profile.CityId,
                        c => c.Id,
                        (up, c) => new
                        {
                            User = up.User,
                            Profile = up.Profile,
                            City = c
                        })
                    
                    .AsQueryable();

                // Грубый гео-фильтр
                if (filters.UseGeolocation && minLat.HasValue)
                {
                    query = query.Where(x =>
                        x.City.Latitude >= minLat &&
                        x.City.Latitude <= maxLat &&
                        x.City.Longitude >= minLon &&
                        x.City.Longitude <= maxLon);
                }

                // Фильтр по городу (если не геолокация)
                if (!filters.UseGeolocation && !string.IsNullOrEmpty(filters.CityId))
                {
                    if (Guid.TryParse(filters.CityId, out var cityGuid))
                    {
                        query = query.Where(x => x.Profile.CityId == cityGuid);
                    }
                }

                // Только пользователи с хотя бы одним общим интересом.
                if (filters.OnlySharedInterests)
                {
                    if (myInterestIds.Count == 0)
                    {
                        return Ok(Array.Empty<object>());
                    }

                    query = query.Where(x => _context.UserInterests
                        .Any(ui => ui.User.Id == x.User.Id && myInterestIds.Contains(ui.Interest.Id)));
                }

                // SortGuid задаёт случайный, но стабильный порядок в рамках одного поиска.
                // Это позволяет менять набор между новыми поисками и сохранять пагинацию.
                var sortSeed = filters.SortGuid == Guid.Empty ? Guid.NewGuid() : filters.SortGuid;
                var matchedCount = await query.CountAsync();
                var candidateCount = Math.Min(matchedCount, maxResults);
                var maxCandidateOffset = matchedCount - candidateCount;
                var seedValue = BitConverter.ToUInt32(sortSeed.ToByteArray(), 0);
                var candidateOffset = maxCandidateOffset == 0
                    ? 0
                    : (int)(seedValue % ((uint)maxCandidateOffset + 1));

                // Сначала берём случайное окно кандидатов по стабильному ключу.
                // Пагинацию применяем после сортировки результатов, чтобы страницы
                // одного поиска использовали один и тот же порядок.
                var data = await query
                    .OrderBy(x => x.User.Id)
                    .Skip(candidateOffset)
                    .Take(candidateCount)
                    .Select(x => new
                    {
                        UserId = x.User.Id,
                        Name = x.User.Caption,
                        BirthDate = x.User.Birthday,
                        Age = today.Year - x.User.Birthday.Year -
                              (today.DayOfYear < x.User.Birthday.DayOfYear ? 1 : 0),
                        CityId = x.City.Id,
                        CityName = x.City.Name,
                        Lat = x.City.Latitude,
                        Lon = x.City.Longitude,
                        Distance = originLatitude.HasValue && originLongitude.HasValue
                            ? Math.Round(
                                (double)Math.Pow(((double)x.City.Latitude - originLatitude.Value) * KmPerDegree, 2) +
                                (double)Math.Pow(((double)x.City.Longitude - originLongitude.Value) * KmPerDegree *
                                                 (double)Math.Cos(originLatitude.Value * Math.PI / 180), 2), 0)
                            : (double?)null,
                        PhotoId = _context.PhotoMain
                            .Where(pm => pm.User.Id == x.User.Id)
                            .Select(pm => pm.PhotoId)
                            .FirstOrDefault(),
                        FirstPhotoId = _context.Photos
                            .Where(p => p.User.Id == x.User.Id)
                            .Select(p => p.Id)
                            .FirstOrDefault()
                    })
                    .ToListAsync();

                // Случайный порядок меняет выдачу для нового seed; расстояние
                // используется как дополнительная сортировка в рамках этого порядка.
                var result = data.Select(x => new
                {
                    photoId = x.PhotoId != Guid.Empty ? x.PhotoId.ToString() : null,
                    firstPhotoId = x.FirstPhotoId != Guid.Empty ? x.FirstPhotoId.ToString() : null,
                    userId = x.UserId,
                    name = x.Name,
                    age = x.Age,
                    cityId = x.CityId.ToString(),
                    distance = x.Distance.HasValue ? (double)Math.Round(Math.Sqrt(x.Distance.Value), 0) : (double?)null
                })
                .OrderBy(x => GetSeededGuidOrder(x.userId, sortSeed))
                .ThenBy(x => x.distance)
                .Distinct()
                .Skip(skip)
                .Take(take)
                .ToList();

                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Ошибка при поиске: " + ex.Message });
            }
        }

        private static Guid GetSeededGuidOrder(Guid userId, Guid seed)
        {
            var userBytes = userId.ToByteArray();
            var seedBytes = seed.ToByteArray();
            for (var i = 0; i < userBytes.Length; i++)
            {
                userBytes[i] ^= seedBytes[i];
            }

            return new Guid(userBytes);
        }

    }
}
