using System.ComponentModel.DataAnnotations;

namespace LP.Server.DTO
{
    public class RegisterModel
    {
        [Required] public string? Username { get; set; }
        [Required] public string? Password { get; set; }

        // Honeypot: real users leave it empty.
        public string? Website { get; set; }

        // Client-side form start timestamp (Unix ms) for min-fill-time check.
        public long? FormStartedAtUnixMs { get; set; }
    }
}
