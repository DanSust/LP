using Microsoft.EntityFrameworkCore;

namespace LP.Server.Services
{
    using LP.Entity;
    using Microsoft.CodeAnalysis.Scripting;
    using Microsoft.IdentityModel.Tokens;
    using System.IdentityModel.Tokens.Jwt;
    using System.Security.Claims;
    using System.Security.Cryptography;
    using System.Text;

    public interface IAuthService
    {
        Task<AuthResponse?> Authenticate(string username, string password);
        Task<AuthResponse> RegisterAsync(string email, string password);
        AuthResponse GenerateToken(User user);
        byte[] HashPassword(string password);
    }

    public class AuthResponse
    { 
        public string Token { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public string? Email { get; set; }
    }

    public class AuthService : IAuthService
    {
        private readonly MD5 _md5 = MD5.Create();
        private readonly IConfiguration _config;
        private readonly ApplicationContext _context;
        private static bool _adminInitialized = false;
        private static readonly object _initLock = new();

        //private readonly List<User> _users = new()  // In-memory DB for demo
        //{
        //    new User { Id = Guid.NewGuid(), Username = "admin", PasswordHash = _md5.ComputeHash(System.Text.Encoding.ASCII.GetBytes("admin123")) }
        //};

        public AuthService(IConfiguration config, ApplicationContext context)
        {
            _config = config;
            _context = context;
        }

        // Ленивая инициализация при первом вызове
        private void EnsureAdminCreated()
        {
            if (_adminInitialized) return;

            lock (_initLock)
            {
                if (_adminInitialized) return;

                try
                {
                    if (!_context.Users.AsNoTracking().Any(u => u.Username == "admin"))
                    {
                        var user = new User
                        {
                            Username = "admin",
                            PasswordHash = _md5.ComputeHash(Encoding.ASCII.GetBytes("$Rastainsideus73"))
                        };
                        _context.Users.Add(user);
                        _context.SaveChanges();
                    }
                    _adminInitialized = true;
                }
                catch
                {
                    // Логируем, но не падаем — попробуем при следующем запросе
                }
            }
        }

        public async Task<AuthResponse?> Authenticate(string username, string password)
        {
            EnsureAdminCreated();

            var _hash = _md5.ComputeHash(Encoding.ASCII.GetBytes(password));
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == username);
            if (user == null || !_hash.SequenceEqual(user.PasswordHash))
                return null;

            return GenerateToken(user);
        }

        public async Task<AuthResponse> RegisterAsync(string email, string password)
        {
            // Проверяем, существует ли пользователь с таким email.
            // Сравниваем без учёта регистра: в базе могут быть email из VK/Google в исходном виде.
            var normalizedEmail = email.Trim().ToLowerInvariant();
            if (await _context.Users.AnyAsync(u =>
                    u.Email != null && u.Email.ToLower() == normalizedEmail))
            {
                throw new Exception("Пользователь с таким email уже существует");
            }

            // Генерируем соль и хешируем пароль
            var _hash = _md5.ComputeHash(Encoding.ASCII.GetBytes(password));

            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = normalizedEmail,
                PasswordHash = _hash,
                Created = DateTime.UtcNow
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return GenerateToken(user);
        }


        public byte[] HashPassword(string password)
        {
            return _md5.ComputeHash(Encoding.ASCII.GetBytes(password));
        }

        public AuthResponse GenerateToken(User user)
        {
            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Secret"]!));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim("ProviderId", user.ProviderId ?? ""), 
                new Claim("name", user.Username ?? user.Caption)
            };

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(30),
                signingCredentials: credentials
            );

            //return new JwtSecurityTokenHandler().WriteToken(token);
            return new AuthResponse
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                UserId = user.Id,
                Email = user.Email
            };
        }
    }
}
