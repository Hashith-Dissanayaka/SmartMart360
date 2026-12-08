using System;

namespace SmartMart360.Core.Models
{
    public class User
    {
        public int UserId { get; set; }

        public string FullName { get; set; } = "";

        public string Username { get; set; } = "";

        public string PasswordHash { get; set; } = "";

        public int RoleId { get; set; }

        public string RoleName { get; set; } = "";

        public bool IsActive { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }

        public DateTime? LastLogin { get; set; }
    }
}