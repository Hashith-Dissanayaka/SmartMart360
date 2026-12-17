using System;

namespace SmartMart360.Core.Models.Business.MasterData
{
    public class Category
    {
        public int CategoryId { get; set; }

        public string CategoryName { get; set; } = "";

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
}