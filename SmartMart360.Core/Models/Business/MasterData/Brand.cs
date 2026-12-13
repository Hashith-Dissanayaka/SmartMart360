using System;

namespace SmartMart360.Core.Models.Business.MasterData
{
    public class Brand
    {
        public int BrandId { get; set; }

        public string BrandName { get; set; } = "";

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
}