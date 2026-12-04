namespace KasseAPI_Final.DTOs
{
    /// <summary>
    /// Katalog kategori satırı. JSON: camelCase. Icon is an emoji (FA source of truth).
    /// </summary>
    public class CatalogCategoryDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>Immutable category slug. POS layout order can match this or <see cref="Name"/>.</summary>
        public string Key { get; set; } = string.Empty;
        public decimal VatRate { get; set; }
        public string? Icon { get; set; }
        public string? Color { get; set; }
        public int SortOrder { get; set; }
    }

    /// <summary>
    /// Katalog ürün satırı; ürün alanları + ürüne atanmış modifier grupları. EF entity dönülmez.
    /// </summary>
    public class CatalogProductDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? NameDe { get; set; }
        public string? NameEn { get; set; }
        public string? NameTr { get; set; }
        public string? Description { get; set; }
        public string? DescriptionDe { get; set; }
        public string? DescriptionEn { get; set; }
        public string? DescriptionTr { get; set; }
        public decimal Price { get; set; }
        public string? ImageUrl { get; set; }
        public int StockQuantity { get; set; }
        public int? MinStockLevel { get; set; }
        public string? Unit { get; set; }
        public int? DurationMinutes { get; set; }
        public string? StaffId { get; set; }
        public bool ImeiTracked { get; set; }
        public bool IsTicket { get; set; }
        public string? ProductCategory { get; set; }
        public Guid? CategoryId { get; set; }
        public string? CategoryIcon { get; set; }
        public string? CategoryColor { get; set; }
        public int TaxType { get; set; }
        public decimal TaxRate { get; set; }
        public bool IsActive { get; set; }
        public bool IsFiscalCompliant { get; set; }
        public string? FiscalCategoryCode { get; set; }
        public bool IsTaxable { get; set; }
        public string? TaxExemptionReason { get; set; }
        public string RksvProductType { get; set; } = "Standard";
        public decimal? Cost { get; set; }
        /// <summary>Ürüne atanmış modifier grupları (Extra Zutaten). POS: modifierGroups[].products only; modifiers not used.</summary>
        public List<ModifierGroupDto> ModifierGroups { get; set; } = new();
    }

    /// <summary>
    /// GET /Product/catalog yanıtı. JSON: camelCase.
    /// </summary>
    public class CatalogResponseDto
    {
        public List<CatalogCategoryDto> Categories { get; set; } = new();
        public List<CatalogProductDto> Products { get; set; } = new();
    }
}
