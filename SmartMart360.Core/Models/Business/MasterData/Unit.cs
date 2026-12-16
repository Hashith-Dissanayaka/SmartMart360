using System;

namespace SmartMart360.Core.Models.Business.MasterData
{
    public class Unit
    {
        public int UnitId { get; set; }

        public string UnitName { get; set; } = "";

        public string UnitSymbol { get; set; } = "";

        public bool AllowsDecimal { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }
    }
}
