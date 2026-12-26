using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers.Base;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Limits;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductLocalizationService = KasseAPI_Final.Services.ProductLocalization;

namespace KasseAPI_Final.Controllers
{
    /// <summary>
    /// POS product read/catalog handlers. Canonical route: <c>api/pos/*</c> (product actions on this controller).
    /// Legacy alias <c>/api/Product/*</c> was removed (2026-08-13); POS clients must call <c>/api/pos/*</c>.
    /// Admin catalog CRUD belongs on <see cref="AdminProductsController"/> (<c>/api/admin/products</c>).
    /// </summary>
    [Route("api/pos")]
    [ApiController]
    [HasPermission(AppPermissions.ProductView)]
    public class ProductController : EntityController<Product>
    {
        private readonly AppDbContext _context;
        private readonly IGenericRepository<Product> _productRepository;
        private readonly ISettingsTenantResolver _settingsTenantResolver;
        private readonly ITenantLimitGuard? _tenantLimitGuard;
        private readonly IProductService? _productService;

        public ProductController(
            AppDbContext context,
            IGenericRepository<Product> productRepository,
            ILogger<ProductController> logger,
            ISettingsTenantResolver settingsTenantResolver,
            ITenantLimitGuard? tenantLimitGuard = null,
            IProductService? productService = null) : base(productRepository, logger)
        {
            _context = context;
            _productRepository = productRepository;
            _settingsTenantResolver = settingsTenantResolver;
            _tenantLimitGuard = tenantLimitGuard;
            _productService = productService;
        }

        private Task<Guid> EffectiveTenantIdAsync(CancellationToken cancellationToken = default) =>
            _settingsTenantResolver.ResolveEffectiveTenantIdAsync(cancellationToken);

        private async Task StampHasVariantsAsync(List<Product> products)
        {
            if (products.Count == 0)
                return;

            var ids = products.Select(product => product.Id).ToList();
            var withVariants = await _context.ProductVariants
                .AsNoTracking()
                .Where(variant => ids.Contains(variant.ProductId))
                .Select(variant => variant.ProductId)
                .Distinct()
                .ToListAsync();
            var variantProducts = withVariants.ToHashSet();
            foreach (var product in products)
                product.HasVariants = variantProducts.Contains(product.Id);
        }

        /// <summary>
        /// Tüm aktif ürünleri getir (sayfalama ile). GET api/pos — base route tek action olmalı (Swagger çakışmasını önler).
        /// </summary>
        [HttpGet]
        public override async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
        {
            return await GetAllPaginated(pageNumber, pageSize, categoryId: null);
        }

        /// <summary>
        /// Tüm aktif ürünleri getir (sayfalama ile, opsiyonel categoryId filtresi). GET api/pos/list
        /// </summary>
        [HttpGet("list")]
        public async Task<IActionResult> GetAllPaginated(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] Guid? categoryId = null)
        {
            try
            {
                var (validPageNumber, validPageSize) = ValidatePagination(pageNumber, pageSize);
                var tenantId = await EffectiveTenantIdAsync();

                var query = _context.Products
                    .AsNoTracking()
                    .Where(p => p.IsActive && p.TenantId == tenantId);
                if (categoryId.HasValue)
                    query = query.Where(p => p.CategoryId == categoryId.Value);
                var totalCount = await query.CountAsync();

                var products = await query
                    .OrderBy(p => p.Category)
                    .ThenBy(p => p.Name)
                    .Skip((validPageNumber - 1) * validPageSize)
                    .Take(validPageSize)
                    .ToListAsync();
                await StampHasVariantsAsync(products);

                var response = new
                {
                    items = products,
                    pagination = new
                    {
                        pageNumber = validPageNumber,
                        pageSize = validPageSize,
                        totalCount = totalCount,
                        totalPages = (int)Math.Ceiling((double)totalCount / validPageSize)
                    }
                };

                _logger.LogInformation("Retrieved {ProductCount} active products from page {PageNumber}", products.Count, validPageNumber);
                return SuccessResponse(response, $"Retrieved {products.Count} active products");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetAllPaginated");
            }
        }

        /// <summary>
        /// Retail barcode lookup. Same product shape as the POS list, including <c>hasVariants</c>.
        /// Unknown or foreign barcodes return 404 <c>BARCODE_NOT_FOUND</c>.
        /// </summary>
        [HttpGet("products/by-barcode/{barcode}")]
        public async Task<IActionResult> GetByBarcode(string barcode, CancellationToken cancellationToken)
        {
            var tenantId = await EffectiveTenantIdAsync(cancellationToken);
            var product = _productService is null
                ? null
                : await _productService.GetByBarcodeAsync(tenantId, barcode, cancellationToken);
            if (product is null)
            {
                return NotFound(new
                {
                    success = false,
                    code = ProductBarcodeWriteResult.NotFoundCode,
                    message = "No product with this barcode was found.",
                    timestamp = DateTime.UtcNow,
                });
            }

            return SuccessResponse(product, "Product found");
        }

        /// <summary>
        /// Tüm aktif ürünleri tek çağrıda getir (sayfalama yok)
        /// </summary>
        [HttpGet("all")]
        public async Task<IActionResult> GetAllWithoutPagination()
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var products = await _context.Products
                    .AsNoTracking()
                    .Where(p => p.IsActive && p.TenantId == tenantId)
                    .OrderBy(p => p.Category)  // kategori adı (string); CategoryId = FK
                    .ThenBy(p => p.Name)
                    .ToListAsync();
                await StampHasVariantsAsync(products);

                _logger.LogInformation("Retrieved {ProductCount} active products without pagination", products.Count);
                return SuccessResponse(products, $"Retrieved {products.Count} active products");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetAllWithoutPagination");
            }
        }

        /// <summary>
        /// Katalog: Kategoriler + ürünler (ürün başına modifierGroups dahil). Flat DTO, EF entity dönülmez; JSON camelCase.
        /// Modifier grupları toplu yüklenir (N+1 yok).
        /// </summary>
        [HttpGet("catalog")]
        public async Task<IActionResult> GetCatalog()
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var activeProducts = await _context.Products
                    .AsNoTracking()
                    .Include(p => p.CategoryNavigation)
                    .Where(p => p.IsActive && p.TenantId == tenantId)
                    .OrderBy(p => p.Category)
                    .ThenBy(p => p.Name)
                    .ToListAsync();

                var productIds = activeProducts.Select(p => p.Id).ToList();

                // Toplu: ürün bazlı atama sırası (productId -> ordered modifierGroupIds)
                var assignments = await _context.ProductModifierGroupAssignments
                    .AsNoTracking()
                    .Where(a => a.TenantId == tenantId && productIds.Contains(a.ProductId))
                    .OrderBy(a => a.SortOrder)
                    .Select(a => new { a.ProductId, a.ModifierGroupId })
                    .ToListAsync();

                var productToGroupIds = assignments
                    .GroupBy(a => a.ProductId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.ModifierGroupId).ToList());

                var allGroupIds = productToGroupIds.Values.SelectMany(x => x).Distinct().ToList();
                List<ModifierGroupDto> emptyGroups = new();

                var categoryList = (await _context.Categories
                    .AsNoTracking()
                    .Where(c => c.IsActive && c.TenantId == tenantId)
                    .OrderBy(c => c.SortOrder)
                    .ThenBy(c => c.Name)
                    .ToListAsync())
                    .Select(MapToCatalogCategoryDto)
                    .ToList();

                if (allGroupIds.Count == 0)
                {
                    var products = activeProducts.Select(p => MapToCatalogProductDto(p, emptyGroups)).ToList();
                    var response = new CatalogResponseDto { Categories = categoryList, Products = products };
                    _logger.LogInformation("Catalog built: {CC} categories, {PC} products (no modifier groups)", categoryList.Count, products.Count);
                    return SuccessResponse(response, $"Retrieved catalog with {categoryList.Count} categories and {products.Count} products");
                }

                // Phase D PR-C: Do not load Modifiers for POS catalog; response uses MapToModifierGroupDtoForPos (Modifiers empty).
                var groups = await _context.ProductModifierGroups
                    .AsNoTracking()
                    .Where(g => g.IsActive && g.TenantId == tenantId && allGroupIds.Contains(g.Id))
                    .Include(g => g.AddOnGroupProducts)
                    .ThenInclude(a => a.Product)
                    .OrderBy(g => g.SortOrder)
                    .ThenBy(g => g.Name)
                    .ToListAsync();

                var groupDict = groups.ToDictionary(g => g.Id);
                var productToModifierGroups = productIds.ToDictionary(
                    pid => pid,
                    pid =>
                    {
                        if (!productToGroupIds.TryGetValue(pid, out var gids))
                            return emptyGroups;
                        return gids
                            .Select(gid => groupDict.TryGetValue(gid, out var grp) ? grp : null)
                            .Where(g => g != null)
                            .Cast<ProductModifierGroup>()
                            .Select(g => MapToModifierGroupDtoForPos(g))
                            .ToList();
                    });

                var productDtos = activeProducts.Select(p => MapToCatalogProductDto(p, productToModifierGroups[p.Id])).ToList();
                var catalogResponse = new CatalogResponseDto { Categories = categoryList, Products = productDtos };

                _logger.LogInformation("Catalog built: {CC} categories, {PC} products with modifier groups", categoryList.Count, productDtos.Count);
                return SuccessResponse(catalogResponse, $"Retrieved catalog with {categoryList.Count} categories and {productDtos.Count} products");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetCatalog");
            }
        }

        private static CatalogCategoryDto MapToCatalogCategoryDto(Category c) =>
            new()
            {
                Id = c.Id,
                Name = c.Name,
                Key = c.Key,
                VatRate = c.VatRate,
                Icon = CategoryAppearance.NormalizeIcon(c.Icon),
                Color = c.Color,
                SortOrder = c.SortOrder
            };

        private static CatalogProductDto MapToCatalogProductDto(Product p, List<ModifierGroupDto> modifierGroups)
        {
            return new CatalogProductDto
            {
                Id = p.Id,
                Name = ProductLocalizationService.ResolveName(p, "de"),
                NameDe = p.NameDe,
                NameEn = p.NameEn,
                NameTr = p.NameTr,
                Description = ProductLocalizationService.ResolveDescription(p, "de"),
                DescriptionDe = p.DescriptionDe,
                DescriptionEn = p.DescriptionEn,
                DescriptionTr = p.DescriptionTr,
                Price = p.Price,
                ImageUrl = p.ImageUrl,
                StockQuantity = p.StockQuantity,
                MinStockLevel = p.MinStockLevel,
                Unit = p.Unit,
                DurationMinutes = p.DurationMinutes,
                StaffId = p.StaffId,
                ImeiTracked = p.ImeiTracked,
                IsTicket = p.IsTicket,
                ProductCategory = p.Category,
                CategoryId = p.CategoryId,
                CategoryIcon = CategoryAppearance.NormalizeIcon(p.CategoryNavigation?.Icon),
                CategoryColor = p.CategoryNavigation?.Color,
                TaxType = p.TaxType,
                TaxRate = p.TaxRate,
                IsActive = p.IsActive,
                IsFiscalCompliant = p.IsFiscalCompliant,
                FiscalCategoryCode = p.FiscalCategoryCode,
                IsTaxable = p.IsTaxable,
                TaxExemptionReason = p.TaxExemptionReason,
                RksvProductType = p.RksvProductType,
                Cost = p.Cost,
                ModifierGroups = modifierGroups
            };
        }

        /// <summary>POS: modifier group with Products only (add-on model). Modifiers not used.</summary>
        private static ModifierGroupDto MapToModifierGroupDtoForPos(ProductModifierGroup g)
        {
            var products = (g.AddOnGroupProducts ?? new List<AddOnGroupProduct>())
                .OrderBy(a => a.SortOrder)
                .Where(a => a.Product != null && a.Product.TenantId == g.TenantId && a.Product.IsActive)
                .Select(a => new AddOnGroupProductItemDto
                {
                    ProductId = a.ProductId,
                    ProductName = ProductLocalizationService.ResolveName(a.Product!, "de"),
                    NameDe = a.Product!.NameDe,
                    NameEn = a.Product.NameEn,
                    NameTr = a.Product.NameTr,
                    Price = a.Product.Price,
                    TaxType = a.Product.TaxType,
                    SortOrder = a.SortOrder
                }).ToList();

            return new ModifierGroupDto
            {
                Id = g.Id,
                Name = g.Name,
                MinSelections = g.MinSelections,
                MaxSelections = g.MaxSelections,
                IsRequired = g.IsRequired,
                SortOrder = g.SortOrder,
                IsActive = g.IsActive,
                Products = products,
#pragma warning disable CS0618 // Empty modifiers list stays on the wire for read compatibility
                Modifiers = new List<ModifierDto>()
#pragma warning restore CS0618
            };
        }

        /// <summary>
        /// Ana sayfa için tüm aktif ürünleri getir (kategori bazlı gruplandırılmış)
        /// </summary>
        [HttpGet("active")]
        public async Task<IActionResult> GetAllActiveProducts()
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var products = await _context.Products
                    .AsNoTracking()
                    .Where(p => p.IsActive && p.TenantId == tenantId)
                    .OrderBy(p => p.Category)
                    .ThenBy(p => p.Name)
                    .Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.Description,
                        p.Price,
                        p.ImageUrl,
                        p.StockQuantity,
                        p.DurationMinutes,
                        p.StaffId,
                        p.ImeiTracked,
                        p.IsTicket,
                        p.TaxType,
                        p.TaxRate,
                        p.IsActive,
                        p.Category
                    })
                    .ToListAsync();

                // Kategori bazlı gruplandırma
                var groupedProducts = products
                    .GroupBy(p => p.Category)
                    .Select(g => new
                    {
                        Category = g.Key,
                        Products = g.Select(p => new
                        {
                            p.Id,
                            p.Name,
                            p.Description,
                            p.Price,
                            p.ImageUrl,
                            p.StockQuantity,
                            p.DurationMinutes,
                            p.StaffId,
                            p.ImeiTracked,
                            p.IsTicket,
                            p.TaxType,
                            p.TaxRate,
                            p.IsActive
                        }).ToList()
                    })
                    .OrderBy(g => g.Category)
                    .ToList();

                // İngilizce teknik log
                _logger.LogInformation("Retrieved {ProductCount} active products grouped by {CategoryCount} categories", products.Count, groupedProducts.Count);

                return SuccessResponse(groupedProducts, $"Retrieved {products.Count} active products grouped by {groupedProducts.Count} categories");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetAllActiveProducts");
            }
        }

        /// <summary>
        /// Debug: Veritabanındaki mevcut kategorileri ve ürünleri göster
        /// </summary>
        [HttpGet("debug/categories-products")]
        public async Task<IActionResult> GetDebugCategoriesAndProducts()
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var allProducts = await _context.Products
                    .AsNoTracking()
                    .Where(p => p.TenantId == tenantId)
                    .ToListAsync();
                var activeProducts = allProducts.Where(p => p.IsActive).ToList();
                var inactiveProducts = allProducts.Where(p => !p.IsActive).ToList();

                var categories = allProducts.Select(p => p.Category).Distinct().OrderBy(c => c).ToList();
                var activeCategories = activeProducts.Select(p => p.Category).Distinct().OrderBy(c => c).ToList();

                var categoryProductCounts = categories.Select(cat => new
                {
                    Category = cat,
                    TotalProducts = allProducts.Count(p => p.Category == cat),
                    ActiveProducts = activeProducts.Count(p => p.Category == cat),
                    InactiveProducts = inactiveProducts.Count(p => p.Category == cat)
                }).ToList();

                var debugInfo = new
                {
                    TotalProducts = allProducts.Count,
                    ActiveProducts = activeProducts.Count,
                    InactiveProducts = inactiveProducts.Count,
                    TotalCategories = categories.Count,
                    ActiveCategories = activeCategories.Count,
                    CategoryList = categories, // Duplicate property ismini önle
                    ActiveCategoryList = activeCategories, // Duplicate property ismini önle
                    CategoryProductCounts = categoryProductCounts,
                    SampleProducts = activeProducts.Take(5).Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.Category,
                        p.IsActive,
                        p.Price
                    }).ToList()
                };

                _logger.LogInformation("Debug info: {ProductCount} active products in {CategoryCount} categories", activeProducts.Count, activeCategories.Count);
                return SuccessResponse(debugInfo, "Debug information retrieved successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetDebugCategoriesAndProducts");
            }
        }

        /// <summary>
        /// Active POS categories with icon/color (same appearance as admin).
        /// </summary>
        [HttpGet("categories")]
        public async Task<IActionResult> GetAllCategories()
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var categories = (await _context.Categories
                    .AsNoTracking()
                    .Where(c => c.IsActive && c.TenantId == tenantId)
                    .OrderBy(c => c.SortOrder)
                    .ThenBy(c => c.Name)
                    .ToListAsync())
                    .Select(MapToCatalogCategoryDto)
                    .ToList();

                _logger.LogInformation("Retrieved {Count} POS categories", categories.Count);

                return SuccessResponse(categories, $"Retrieved {categories.Count} categories");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetAllCategories");
            }
        }

        /// <summary>
        /// Kategoriye göre ürünleri getir
        /// </summary>
        [HttpGet("category/{categoryName}")]
        public async Task<IActionResult> GetProductsByCategory(string categoryName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(categoryName))
                {
                    return ErrorResponse("Category name cannot be empty", 400);
                }

                var tenantId = await EffectiveTenantIdAsync();
                var products = await _context.Products
                    .AsNoTracking()
                    .Where(p => p.TenantId == tenantId && p.Category == categoryName && p.IsActive)
                    .OrderBy(p => p.Name)
                    .Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.Description,
                        p.Price,
                        p.ImageUrl,
                        p.StockQuantity,
                        p.TaxType,
                        p.TaxRate,
                        p.IsActive,
                        p.Category
                    })
                    .ToListAsync();

                _logger.LogInformation("Retrieved {ProductCount} products for category: {CategoryName}", products.Count, categoryName);
                return SuccessResponse(products, $"Retrieved {products.Count} products for category {categoryName}");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetProductsByCategory");
            }
        }

        /// <summary>
        /// Stok durumuna göre ürünleri getir
        /// </summary>
        [HttpGet("stock/{status}")]
        public async Task<IActionResult> GetProductsByStockStatus(string status)
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var products = status switch
                {
                    "in-stock" => await _context.Products
                        .AsNoTracking()
                        .Where(p => p.TenantId == tenantId && p.StockQuantity > p.MinStockLevel && p.IsActive)
                        .OrderBy(p => p.Name)
                        .ToListAsync(),

                    "out-of-stock" => await _context.Products
                        .AsNoTracking()
                        .Where(p => p.TenantId == tenantId && p.StockQuantity == 0 && p.IsActive)
                        .OrderBy(p => p.Name)
                        .ToListAsync(),

                    "low-stock" => await _context.Products
                        .AsNoTracking()
                        .Where(p => p.TenantId == tenantId && p.StockQuantity <= p.MinStockLevel && p.StockQuantity > 0 && p.IsActive)
                        .OrderBy(p => p.Name)
                        .ToListAsync(),

                    _ => throw new ArgumentException("Invalid stock status. Use: in-stock, out-of-stock, or low-stock")
                };

                _logger.LogInformation("Retrieved {ProductCount} products with stock status: {Status}", products.Count, status);
                return SuccessResponse(products, $"Retrieved {products.Count} products with {status} status");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetProductsByStockStatus");
            }
        }

        /// <summary>
        /// Ürün arama (çoklu kriter ile)
        /// </summary>
        [HttpGet("search")]
        public async Task<IActionResult> SearchProducts(
            [FromQuery] string? name,
            [FromQuery] string? category)
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var query = _context.Products.AsNoTracking().Where(p => p.IsActive && p.TenantId == tenantId);

                if (!string.IsNullOrWhiteSpace(name))
                {
                    query = query.Where(p => p.Name.ToLower().Contains(name.ToLower()));
                }

                if (!string.IsNullOrWhiteSpace(category))
                {
                    query = query.Where(p => p.Category.ToLower().Contains(category.ToLower()));
                }

                var products = await query.OrderBy(p => p.Name).ToListAsync();

                _logger.LogInformation("Search completed. Found {ProductCount} products matching criteria", products.Count);
                return SuccessResponse(products, $"Found {products.Count} products matching search criteria");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "SearchProducts");
            }
        }

        /// <summary>
        /// Ürüne atanmış modifier gruplarını getir (Extra Zutaten). Admin / POS.
        /// </summary>
        [HttpGet("{id:guid}/modifier-groups")]
        public async Task<IActionResult> GetProductModifierGroups(Guid id)
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var product = await _context.Products
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId);
                if (product == null)
                    return ErrorResponse("Product not found.", 404);

                var assignmentGroupIds = await _context.ProductModifierGroupAssignments
                    .AsNoTracking()
                    .Where(a => a.ProductId == id && a.TenantId == tenantId)
                    .OrderBy(a => a.SortOrder)
                    .Select(a => a.ModifierGroupId)
                    .ToListAsync();

                if (assignmentGroupIds.Count == 0)
                    return SuccessResponse(new List<ModifierGroupDto>(), "No modifier groups assigned.");

                // Phase D PR-C: Do not load Modifiers for POS; response uses MapToModifierGroupDtoForPos (Modifiers empty).
                var groups = await _context.ProductModifierGroups
                    .AsNoTracking()
                    .Where(g => g.IsActive && g.TenantId == tenantId && assignmentGroupIds.Contains(g.Id))
                    .Include(g => g.AddOnGroupProducts)
                    .ThenInclude(a => a.Product)
                    .OrderBy(g => g.SortOrder)
                    .ThenBy(g => g.Name)
                    .ToListAsync();

                var ordered = assignmentGroupIds
                    .Select(gid => groups.FirstOrDefault(g => g.Id == gid))
                    .Where(g => g != null)
                    .Cast<ProductModifierGroup>()
                    .ToList();

                var dtos = ordered.Select(g => MapToModifierGroupDtoForPos(g)).ToList();

                return SuccessResponse(dtos, "Product modifier groups retrieved.");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Product.GetProductModifierGroups");
            }
        }

        /// <summary>
        /// Ürüne modifier gruplarını ata. Mevcut atamalar replace edilir.
        /// </summary>
        [HasPermission(AppPermissions.ProductManage)]
        [HttpPost("{id:guid}/modifier-groups")]
        public async Task<IActionResult> SetProductModifierGroups(Guid id, [FromBody] SetProductModifierGroupsRequest request)
        {
            try
            {
                var tenantId = await EffectiveTenantIdAsync();
                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId);
                if (product == null)
                    return ErrorResponse("Product not found.", 404);

                var existing = await _context.ProductModifierGroupAssignments
                    .Where(a => a.ProductId == id && a.TenantId == tenantId)
                    .ToListAsync();
                _context.ProductModifierGroupAssignments.RemoveRange(existing);

                if (request.ModifierGroupIds != null && request.ModifierGroupIds.Count > 0)
                {
                    var groupIds = request.ModifierGroupIds.Distinct().ToList();
                    var existingGroups = await _context.ProductModifierGroups
                        .Where(g => g.IsActive && g.TenantId == tenantId && groupIds.Contains(g.Id))
                        .Select(g => g.Id)
                        .ToListAsync();

                    int sortOrder = 0;
                    foreach (var gid in groupIds)
                    {
                        if (!existingGroups.Contains(gid))
                            continue;
                        _context.ProductModifierGroupAssignments.Add(new ProductModifierGroupAssignment
                        {
                            ProductId = id,
                            ModifierGroupId = gid,
                            TenantId = tenantId,
                            SortOrder = sortOrder++
                        });
                    }
                }

                await _context.SaveChangesAsync();
                _logger.LogInformation("Product {ProductId} modifier groups updated.", id);
                return SuccessResponse(new { productId = id, count = request.ModifierGroupIds?.Count ?? 0 }, "Modifier groups updated.");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Product.SetProductModifierGroups");
            }
        }

        /// <summary>
        /// Create product (compatibility). Prefer <c>POST /api/admin/products</c> (<see cref="AdminProductsController"/>) for new Admin features.
        /// </summary>
        [HasPermission(AppPermissions.ProductManage)]
        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] Product product)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return ErrorResponse("Invalid product data", 400);
                }

                // RKSV validasyonu
                var validationResult = await ValidateProductForRKSVAsync(product);
                if (!validationResult.IsValid)
                {
                    return ErrorResponse(validationResult.ErrorMessage ?? "Invalid product data", 400);
                }

                // CategoryId'den kategori adını senkronize et
                var tenantId = await EffectiveTenantIdAsync();

                if (_tenantLimitGuard != null)
                {
                    try
                    {
                        await _tenantLimitGuard.EnsureCanCreateProductAsync(tenantId);
                    }
                    catch (LimitExceededException ex)
                    {
                        return Conflict(ex.ToConflictBody());
                    }
                }

                var category = await _context.Categories
                    .FirstOrDefaultAsync(c => c.Id == product.CategoryId && c.TenantId == tenantId);
                if (category == null || !category.IsActive)
                    return ErrorResponse("Category not found or inactive", 400);
                product.Category = category.Name;

                // Audit alanları
                product.CreatedAt = DateTime.UtcNow;
                product.UpdatedAt = DateTime.UtcNow;
                product.CreatedBy = User.Identity?.Name ?? "system";
                product.UpdatedBy = User.Identity?.Name ?? "system";
                product.IsActive = true;

                var createdProduct = await _productRepository.AddAsync(product);

                _logger.LogInformation("Product created successfully: {Name} (ID: {Id})", product.Name, createdProduct.Id);
                return SuccessResponse(createdProduct, "Product created successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Create");
            }
        }

        /// <summary>
        /// Ürün güncelle
        /// </summary>
        [HasPermission(AppPermissions.ProductManage)]
        [HttpPut("{id}")]
        public override async Task<IActionResult> Update(Guid id, [FromBody] Product product)
        {
            try
            {
                if (id != product.Id)
                {
                    return ErrorResponse("ID mismatch", 400);
                }

                if (!ModelState.IsValid)
                {
                    return ErrorResponse("Invalid product data", 400);
                }

                // RKSV validasyonu
                var validationResult = await ValidateProductForRKSVAsync(product);
                if (!validationResult.IsValid)
                {
                    return ErrorResponse(validationResult.ErrorMessage ?? "Invalid product data", 400);
                }

                var existingProduct = await _productRepository.GetByIdAsync(id);
                if (existingProduct == null)
                {
                    return ErrorResponse("Product not found", 404);
                }

                // categoryId güncellenmişse kategori adını Product.Category ile senkronize et
                if (product.CategoryId != Guid.Empty)
                {
                    var tenantId = await EffectiveTenantIdAsync();
                    var category = await _context.Categories
                        .FirstOrDefaultAsync(c => c.Id == product.CategoryId && c.TenantId == tenantId);
                    if (category == null || !category.IsActive)
                        return ErrorResponse("Category not found or inactive", 400);
                    product.Category = category.Name;
                }

                // Audit alanları
                product.UpdatedAt = DateTime.UtcNow;
                product.UpdatedBy = User.Identity?.Name ?? "system";
                product.CreatedAt = existingProduct.CreatedAt;
                product.CreatedBy = existingProduct.CreatedBy;

                var updatedProduct = await _productRepository.UpdateAsync(product);

                _logger.LogInformation("Product updated successfully: {Name} (ID: {Id})", product.Name, id);
                return SuccessResponse(updatedProduct, "Product updated successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Update");
            }
        }

        /// <summary>
        /// Ürün stok güncelle
        /// </summary>
        [HasPermission(AppPermissions.ProductManage)]
        [HttpPut("stock/{id}")]
        public async Task<IActionResult> UpdateProductStock(Guid id, [FromBody] UpdateStockRequest request)
        {
            try
            {
                if (request.Quantity < 0)
                {
                    return ErrorResponse("Stock quantity cannot be negative", 400);
                }

                var product = await _productRepository.GetByIdAsync(id);
                if (product == null)
                {
                    return ErrorResponse("Product not found", 404);
                }

                // Transaction kullanarak stok güncelle
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var oldStock = product.StockQuantity;
                    product.StockQuantity = request.Quantity;
                    product.UpdatedAt = DateTime.UtcNow;
                    product.UpdatedBy = User.Identity?.Name ?? "system";

                    var updatedProduct = await _productRepository.UpdateAsync(product);

                    await transaction.CommitAsync();

                    _logger.LogInformation("Product stock updated: {Name} (ID: {Id}) - Old: {OldStock}, New: {NewStock}", product.Name, id, oldStock, request.Quantity);
                    return SuccessResponse(updatedProduct, "Product stock updated successfully");
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
            catch (Exception ex)
            {
                return HandleException(ex, "UpdateProductStock");
            }
        }

        /// <summary>
        /// RKSV uyumlu ürün validasyonu
        /// </summary>
        private async Task<ValidationResult> ValidateProductForRKSVAsync(Product product)
        {
            // Fiyat kontrolü
            if (product.Price <= 0)
            {
                return ValidationResult.Error("Price must be greater than zero");
            }

            // Stok kontrolü
            if (product.StockQuantity < 0)
            {
                return ValidationResult.Error("Stock quantity cannot be negative");
            }

            // Minimum stok seviyesi kontrolü
            if (product.MinStockLevel < 0)
            {
                return ValidationResult.Error("Minimum stock level cannot be negative");
            }

            // Kategori kontrolü (CategoryId zorunlu)
            if (product.CategoryId == Guid.Empty)
            {
                return ValidationResult.Error("CategoryId is required");
            }

            // Vergi tipi kontrolü
            if (!TaxTypes.All.Contains(product.TaxType))
            {
                return ValidationResult.Error($"Tax type must be one of: {string.Join(", ", TaxTypes.All)}");
            }

            // RKSV Compliance Validations
            if (!product.IsFiscalCompliant)
            {
                return ValidationResult.Error("Product must be fiscally compliant for RKSV standards");
            }

            if (!product.IsTaxable && string.IsNullOrWhiteSpace(product.TaxExemptionReason))
            {
                return ValidationResult.Error("Tax exemption reason is required for non-taxable products");
            }

            if (!RksvProductTypes.IsValidRksvType(product.RksvProductType))
            {
                return ValidationResult.Error($"RKSV product type must be one of: {string.Join(", ", RksvProductTypes.All)}");
            }

            // Austrian VAT Rate Validation
            var expectedTaxRate = TaxTypes.GetTaxRate(product.TaxType);
            if (product.TaxRate != expectedTaxRate)
            {
                return ValidationResult.Error($"Tax rate mismatch: Expected {expectedTaxRate}% for {product.TaxType} tax type");
            }

            return ValidationResult.Success();
        }

        /// <summary>
        /// Sayfalama validasyonu
        /// </summary>
        private (int pageNumber, int pageSize) ValidatePagination(int pageNumber, int pageSize)
        {
            var validPageNumber = Math.Max(1, pageNumber);
            var validPageSize = Math.Clamp(pageSize, 1, 100);
            return (validPageNumber, validPageSize);
        }
    }

    /// <summary>
    /// Stok güncelleme request modeli
    /// </summary>
    public class UpdateStockRequest
    {
        public int Quantity { get; set; }
    }

    /// <summary>
    /// Validasyon sonucu
    /// </summary>
    public class ValidationResult
    {
        public bool IsValid { get; private set; }
        public string? ErrorMessage { get; private set; }

        private ValidationResult(bool isValid, string? errorMessage = null)
        {
            IsValid = isValid;
            ErrorMessage = errorMessage;
        }

        public static ValidationResult Success() => new(true);
        public static ValidationResult Error(string message) => new(false, message);
    }
}
