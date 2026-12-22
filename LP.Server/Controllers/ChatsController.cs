using LP.Common.Interfaces;
using LP.Entity;
//using LP.Entity.Migrations;
using LP.Entity.Store;
using LP.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.CodeAnalysis.Host;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace LP.Server.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class ChatsController : BaseAuthController
    {
        private readonly ILikeRestrictionService _likeService;
        private readonly IDialogStartersService _dialogStartersService;
        private readonly IMeetingRouteService _meetingRouteService;
        private readonly IWebHostEnvironment _environment;
        public ChatsController(
            ApplicationContext context,
            ILikeRestrictionService likeService,
            IDialogStartersService dialogStartersService,
            IMeetingRouteService meetingRouteService,
            IWebHostEnvironment environment
            ) : base(context)
        {
            _likeService = likeService;
            _dialogStartersService = dialogStartersService;
            _meetingRouteService = meetingRouteService;
            _environment = environment;
        }

        [Authorize]
        [HttpGet("dialog-starters/{userId:guid}")]
        public async Task<IActionResult> GetDialogStarters(Guid userId, CancellationToken ct)
        {
            if (userId == Guid.Empty)
            {
                return BadRequest(new { error = "Некорректный пользователь" });
            }

            var result = await _dialogStartersService.GetForUserAsync(UserId, userId, ct);
            return Ok(result);
        }

        /// <summary>
        /// «Идеи для встречи»: три шага после взаимного лайка,
        /// одинаковые варианты для обоих и без точного адреса.
        /// </summary>
        [Authorize]
        [HttpGet("meeting-route/{userId:guid}")]
        public async Task<IActionResult> GetMeetingRoute(Guid userId, CancellationToken ct)
        {
            if (userId == Guid.Empty || userId == UserId)
            {
                return BadRequest(new { error = "Некорректный пользователь" });
            }

            //if (!await _likeService.HasMutualLikeAsync(UserId, userId))
            //{
            //    return BadRequest(new
            //    {
            //        error = "Маршрут доступен после взаимного лайка",
            //        code = "MUTUAL_LIKE_REQUIRED"
            //    });
            //}

            var route = await _meetingRouteService.GetRouteAsync(UserId, userId, ct);
            if (route == null)
            {
                return BadRequest(new { error = "Маршрут недоступен" });
            }

            return Ok(route);
        }

        [Authorize]
        [HttpPost("meeting-route/{userId:guid}")]
        public async Task<IActionResult> SaveMeetingRouteChoice(
            Guid userId,
            [FromBody] MeetingRouteChoiceRequest request,
            CancellationToken ct)
        {
            if (userId == Guid.Empty || userId == UserId || request == null)
            {
                return BadRequest(new { error = "Некорректный запрос" });
            }

            //if (!await _likeService.HasMutualLikeAsync(UserId, userId))
            //{
            //    return BadRequest(new
            //    {
            //        error = "Маршрут доступен после взаимного лайка",
            //        code = "MUTUAL_LIKE_REQUIRED"
            //    });
            //}

            var route = await _meetingRouteService.SaveChoiceAsync(
                UserId, userId, request.Step, request.OptionId, ct);
            if (route == null)
            {
                return BadRequest(new { error = "Некорректный выбор" });
            }

            return Ok(route);
        }

        [Authorize]
        [HttpPost("get-or-create/{Id}")]
        public async Task<IActionResult> GetOrCreateChat(Guid Id)
        {
            var currentUserId = UserId;

            if (Id == Guid.Empty || Id == currentUserId)
            {
                return BadRequest(new { error = "Некорректный пользователь" });
            }

            // Блокировка в любую сторону запрещает переписку и создание чата.
            if (await _context.IsBlockedEitherWayAsync(currentUserId, Id))
            {
                return BadRequest(new
                {
                    error = "Переписка с этим пользователем недоступна",
                    code = "USER_BLOCKED"
                });
            }

            // Проверяем ограничение WithLikes через сервис
            var canChat = await _likeService.CanSendMessageAsync(currentUserId, Id);
            if (!canChat)
            {
                var status = await _likeService.GetLikeStatusAsync(currentUserId, Id);

                return BadRequest(new
                {
                    error = "Для начала переписки нужен взаимный лайк",
                    code = "MUTUAL_LIKE_REQUIRED",
                    iLiked = status.ILiked,
                    theyLiked = status.TheyLiked,
                    requiresMutualLike = true
                });
            }

            // Ищем существующий чат между текущим пользователем и целевым
            var existingChat = await _context.Chats
                .FirstOrDefaultAsync(c =>
                    (c.Owner == currentUserId && c.UserId == Id) ||
                    (c.Owner == Id && c.UserId == currentUserId));

            if (existingChat != null)
            {
                return Ok(await ToChatListItem(existingChat, currentUserId));
            }

            // Создаем новый чат сразу, чтобы он был виден в списке до первого сообщения
            var newChat = new Chat
            {
                Id = Guid.NewGuid(),
                Owner = currentUserId,
                UserId = Id,
                Time = DateTime.Now,
                Name = $"chat_{Guid.NewGuid()}" // Можно заменить на имя собеседника
            };

            _context.Chats.Add(newChat);
            await _context.SaveChangesAsync();

            return Ok(await ToChatListItem(newChat, currentUserId));
        }

        /// <summary>
        /// Возвращает чат в том же формате, что и список чатов,
        /// чтобы клиент мог сразу добавить его в список без повторной загрузки.
        /// </summary>
        private async Task<object> ToChatListItem(Chat chat, Guid currentUserId)
        {
            var otherUserId = chat.Owner == currentUserId ? chat.UserId : chat.Owner;

            var name = await _context.Users
                .Where(u => u.Id == otherUserId)
                .Select(u => u.Caption)
                .FirstOrDefaultAsync() ?? "Неизвестный";

            var lastMessageTime = await _context.Messages
                .Where(m => m.ChatId == chat.Id)
                .OrderByDescending(m => m.Time)
                .Select(m => (DateTime?)m.Time)
                .FirstOrDefaultAsync();

            var unreadMessagesCount = await _context.Messages.CountAsync(message =>
                message.ChatId == chat.Id &&
                message.UserId != currentUserId &&
                message.Status == "delivered");

            return new
            {
                chatId = chat.Id,
                id = chat.Id,
                name,
                owner = chat.Owner,
                userId = otherUserId,
                time = chat.Time,
                unreadMessagesCount,
                lastMessageTime
            };
        }

        [Authorize]
        [HttpGet("delete/{Id}")]
        public async Task<IActionResult> DeleteChat(Guid id)
        {
            var chat = await _context.Chats
                .FirstOrDefaultAsync(c => c.Id == id);
            if (chat == null)
                return NotFound(new { error = "Chat not found" });

            // Создаем execution strategy для поддержки транзакций с повторами
            var strategy = _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    await _context.ChatReviews.Where(x => x.ChatId == id).ExecuteDeleteAsync();
                    await _context.Messages.Where(x => x.ChatId == id).ExecuteDeleteAsync();
                    _context.Chats.Remove(chat);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    return Ok(new { chatId = id, owner = chat.Owner, userId = chat.UserId });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return StatusCode(500, new { error = "Failed to delete chat" });
                }
            });
        }

        [Authorize]
        [HttpGet("list")]
        public async Task<IActionResult> List()
        {
            // Чаты с заблокированными пользователями (в любую сторону) не показываем.
            var blockedIds = await _context.BlockedUserIds(UserId).ToListAsync();

            //return Ok(await _context.Chats.Where(x=>x.Owner == UserId || x.UserId == UserId).OrderByDescending(x => x.Time).ToListAsync());
            var chats = await _context.Chats
                .Where(chat => (chat.Owner == UserId || chat.UserId == UserId) &&
                               !blockedIds.Contains(chat.Owner) &&
                               !blockedIds.Contains(chat.UserId))
                .Select(chat => new
                {
                    chat.Id,
                    Name = _context.Users
                        .Where(u => u.Id == (chat.Owner == UserId ? chat.UserId : chat.Owner))
                        .Select(u => u.Caption)
                        .FirstOrDefault() ?? "Неизвестный",
                    chat.Owner,
                    UserId = chat.Owner == UserId ? chat.UserId : chat.Owner,
                    chat.Time,
                    UnreadMessagesCount = _context.Messages.Count(message =>
                        message.ChatId == chat.Id &&
                        message.UserId != UserId &&
                        message.Status == "delivered"),
                    LastMessageTime = _context.Messages
                        .Where(m => m.ChatId == chat.Id)
                        .OrderByDescending(m => m.Time)
                        .Select(m => (DateTime?)m.Time)
                        .FirstOrDefault()
                })
                .ToListAsync();

            // Чаты без сообщений сортируем по времени создания, чтобы только что
            // созданный чат не оказывался в самом конце списка.
            return Ok(chats
                .OrderByDescending(chat => chat.LastMessageTime ?? chat.Time)
                .ToList());
        }

        [Authorize]
        [HttpGet("{id}")]
        public async Task<IActionResult> Get(Guid id)
        {
            return Ok(await _context.Messages
                .Where(x => x.ChatId == id)
                .OrderBy(x => x.Time)
                .Select(msg => new
                {
                    chatId = id,
                    id = msg.Id,
                    status = msg.Status,
                    text = msg.Text,
                    time = msg.Time,
                    userId = msg.UserId,
                    own = msg.UserId == UserId
                })
                .ToListAsync()
            );
        }

        [Authorize]
        [HttpGet("review-criteria")]
        public async Task<IActionResult> GetReviewCriteria()
        {
            var criteria = await _context.ReviewCriteria.AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.SortOrder)
                .Select(x => new { x.Code, x.Name })
                .ToListAsync();

            return Ok(criteria);
        }

        [Authorize]
        [HttpGet("{id:guid}/review")]
        public async Task<IActionResult> GetReviewStatus(Guid id)
        {
            var chat = await _context.Chats.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (chat == null) return NotFound();
            if (chat.Owner != UserId && chat.UserId != UserId) return Forbid();

            var ratedUserId = chat.Owner == UserId ? chat.UserId : chat.Owner;
            var myReview = await _context.ChatReviews.AsNoTracking()
                .AnyAsync(r => r.ChatId == id && r.ReviewerId == UserId);
            var eligible = _environment.IsDevelopment();
            if (!eligible)
            {
                var ownMessages = await _context.Messages.CountAsync(m => m.ChatId == id && m.UserId == UserId && m.MessageType == 0);
                var otherMessages = await _context.Messages.CountAsync(m => m.ChatId == id && m.UserId == ratedUserId && m.MessageType == 0);
                eligible = chat.Time <= DateTime.Now.AddHours(-24) && ownMessages >= 3 && otherMessages >= 3;
            }

            return Ok(new
            {
                eligible,
                hasVoted = myReview
            });
        }

        [Authorize]
        [HttpPost("{id:guid}/review")]
        public async Task<IActionResult> SubmitReview(Guid id, [FromBody] CreateChatReview request)
        {
            if (request.Rating is < 1 or > 5) return BadRequest(new { error = "Оценка должна быть от 1 до 5" });
            var allowedTags = new[] { "pleasant", "fake", "spam" };
            if (request.Tag != null && !allowedTags.Contains(request.Tag)) return BadRequest(new { error = "Некорректная метка" });

            var chat = await _context.Chats.FirstOrDefaultAsync(c => c.Id == id);
            if (chat == null) return NotFound();
            if (chat.Owner != UserId && chat.UserId != UserId) return Forbid();
            var ratedUserId = chat.Owner == UserId ? chat.UserId : chat.Owner;
            if (!_environment.IsDevelopment())
            {
                if (chat.Time > DateTime.Now.AddHours(-24))
                    return BadRequest(new { error = "Оценить диалог можно через 24 часа после его создания" });

                var messageCounts = await _context.Messages.Where(m => m.ChatId == id && m.MessageType == 0)
                    .GroupBy(m => m.UserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync();
                if ((messageCounts.FirstOrDefault(x => x.UserId == UserId)?.Count ?? 0) < 3 ||
                    (messageCounts.FirstOrDefault(x => x.UserId == ratedUserId)?.Count ?? 0) < 3)
                    return BadRequest(new { error = "Для оценки нужно не менее трёх сообщений от каждого участника" });
            }

            if (await _context.ChatReviews.AnyAsync(r => r.ChatId == id && r.ReviewerId == UserId))
                return Conflict(new { error = "Вы уже оценили этот диалог" });

            var selectedCodes = (request.Criteria ?? []).Distinct().ToList();
            var selectedCriteria = await _context.ReviewCriteria
                .Where(x => x.IsActive && selectedCodes.Contains(x.Code))
                .ToListAsync();
            if (selectedCriteria.Count != selectedCodes.Count)
                return BadRequest(new { error = "Список критериев содержит неизвестные значения" });

            var review = new ChatReview
            {
                ChatId = id, ReviewerId = UserId, RatedUserId = ratedUserId,
                Rating = request.Rating,
                Tag = request.Tag
            };
            _context.ChatReviews.Add(review);
            _context.ChatReviewCriteria.AddRange(selectedCriteria.Select(criterion => new ChatReviewCriterion
            {
                ChatReviewId = review.Id,
                ReviewCriterionId = criterion.Id
            }));
            await _context.SaveChangesAsync();
            return Ok(new { submitted = true });
        }

        public sealed class CreateChatReview
        {
            public int Rating { get; set; }
            public List<string> Criteria { get; set; } = [];
            public string? Tag { get; set; }
        }

        [Authorize]
        [HttpPost("like/{id}")]
        public async Task<IActionResult> Like(Guid id)
        {
            var chat = await _context.Chats.FindAsync(id);

            if (chat == null)
            {
                _context.Chats.Add(new Chat() { Id = id, Owner = UserId, Time = DateTime.Now, Name = "chat_" + id.ToString() });
            }

            await _context.SaveChangesAsync();

            return Ok(id);
        }

        [Authorize]
        [HttpGet("questions/{userId}")]
        public async Task<IActionResult> GetQuestions(Guid userId) =>
            Ok(await _context.UserQuestions.Where(q => q.User.Id == userId).OrderBy(x=>x.Order).ToListAsync());



    }
}
