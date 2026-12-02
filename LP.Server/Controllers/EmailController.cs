using System.Text.Json;
using LP.Entity;
using LP.Entity.Store;
using LP.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace LP.Server.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class EmailController : BaseAuthController
    {
        private readonly IEmailService _service;

        public EmailController(ApplicationContext context, IEmailService service) : base(context)
        {
            _service = service;
        }

        [Authorize]
        [HttpPost("auth")]
        public async Task<IActionResult> Auth([FromQuery] string email, [FromQuery] string link)
        {
            try
            {
                var normalizedEmail = (email ?? string.Empty).Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(normalizedEmail))
                    return BadRequest(new { message = "Укажите email" });

                var takenByOther = await _context.Users.AnyAsync(u =>
                    u.Id != UserId &&
                    u.Email != null &&
                    u.Email.ToLower() == normalizedEmail);

                if (takenByOther)
                    return BadRequest(new { message = "Этот email уже используется другим аккаунтом" });

                var user = await _context.Users.FirstOrDefaultAsync(u =>
                    u.Email != null && u.Email.ToLower() == normalizedEmail);
                if (user == null)
                    return BadRequest(new { message = "Пользователь не найден" });

                var token = Guid.NewGuid().ToString();
                user.EmailConfirmation = new EmailConfirmation
                {
                    ConfirmationToken = token,
                    TokenExpires = DateTime.UtcNow.AddHours(24),
                    IsConfirmed = false
                };
                await _context.SaveChangesAsync();

                var storedEmail = user.Email ?? normalizedEmail;
                var confirmationLink = $"https://made4love.ru/api/Email/confirm?email={Uri.EscapeDataString(storedEmail)}&token={token}";
                await _service.SendConfirmationEmailAsync(storedEmail, confirmationLink);

                return Ok(new { message = "Письмо для подтверждения email отправлено" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Email auth send error: {ex.Message}");
                return BadRequest(new { message = "Не удалось отправить письмо. Проверьте настройки почты или попробуйте позже." });
            }
        }

        [AllowAnonymous]
        [HttpGet("confirm")]
        public async Task<IActionResult> ConfirmEmail([FromQuery] string token, [FromQuery] string email)
        {
            var user = await _context.Users
                .Include(u => u.EmailConfirmation)
                .FirstOrDefaultAsync(u => u.Email == email);

            if (user?.EmailConfirmation == null)
                return BadRequest(new { message = "Пользователь не найден" });

            if (user.EmailConfirmation.ConfirmationToken != token)
                return BadRequest(new { message = "Неверный токен" });

            if (user.EmailConfirmation.TokenExpires < DateTime.UtcNow)
                return BadRequest(new { message = "Срок действия токена истек" });

            // Подтверждаем
            user.EmailConfirmation.IsConfirmed = true;
            user.EmailConfirmation.ConfirmationToken = null;
            user.EmailConfirmation.TokenExpires = null;

            await _context.SaveChangesAsync();

            //return Ok(new { message = "Email успешно подтвержден" });
            return LocalRedirect("/profile");
        }
    }
}