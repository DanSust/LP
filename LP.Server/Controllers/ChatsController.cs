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
        public ChatsController(
            ApplicationContext context,
            ILikeRestrictionService likeService,
            IDialogStartersService dialogStartersService
            ) : base(context)
        {
            _likeService = likeService;
            _dialogStartersService = dialogStartersService;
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