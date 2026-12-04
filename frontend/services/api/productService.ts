import { apiClient } from './config';
import { handleAPIError, ErrorMessages } from '../errorService'; // ✅ YENİ: Standardize error handling
import { API_PATHS } from './apiPaths'; // ✅ Centralized swagger-accurate paths
import type { ModifierGroupDto } from './productModifiersService';
import { safeLog } from '../../utils/loggingUtils';
import { sessionManager } from '../session/sessionManager';

// Cache sistemi - API çağrılarının tekrarlanmasını önler
export const productCache = {
  products: null as Product[] | null,
  categories: null as ProductCategory[] | null,
  lastFetch: null as number | null,
  cacheTimeout: 15 * 60 * 1000, // 15 dakika cache süresi

  isExpired() {
    if (!this.lastFetch) return true;
    return Date.now() - this.lastFetch > this.cacheTimeout;
  },

  clear() {
    this.products = null;
    this.categories = null;
    this.lastFetch = null;
  },
};

// RKSV uyumlu vergi tipleri - Backend ile senkron
export const TaxTypes = {
  Standard: 'Standard', // %20
  Reduced: 'Reduced', // %10 (gıda, kitap, vb.)
  Special: 'Special', // %13 (konaklama, vb.)
  Exempt: 'Exempt', // %0 (vergisiz)
} as const;

export type TaxType = (typeof TaxTypes)[keyof typeof TaxTypes];

// RKSV ürün tipleri - Avusturya kasa sistemi standartları
export const RksvProductTypes = {
  Standard: 'Standard', // Standart ürün
  Reduced: 'Reduced', // İndirimli vergi oranı
  Special: 'Special', // Özel vergi oranı
  Exempt: 'Exempt', // Vergi muaf
  Service: 'Service', // Hizmet
  Digital: 'Digital', // Dijital ürün
} as const;

export type RksvProductType = (typeof RksvProductTypes)[keyof typeof RksvProductTypes];

// RKSV uyumlu ürün interface'i - Backend ile senkron
export interface Product {
  id: string;
  name: string;
  nameDe?: string | null;
  nameEn?: string | null;
  nameTr?: string | null;
  description?: string;
  descriptionDe?: string | null;
  descriptionEn?: string | null;
  descriptionTr?: string | null;
  price: number;
  stockQuantity: number;
  minStockLevel: number; // Minimum stok seviyesi
  unit: string;
  durationMinutes?: number | null;
  staffId?: string | null;
  imeiTracked?: boolean;
  isTicket?: boolean;
  hasVariants?: boolean;
  barcode?: string | null;
  category: string;
  taxType: TaxType; // RKSV vergi tipleri
  isActive: boolean;
  imageUrl?: string;
  createdAt: string;
  updatedAt: string;

  // Maliyet bilgileri
  cost: number; // Ürün maliyeti
  taxRate: number; // Vergi oranı

  // RKSV Compliance Fields - Avusturya vergi uyumu
  isFiscalCompliant: boolean; // RKSV fiscal compliance flag
  fiscalCategoryCode?: string; // Avusturya vergi kategorisi kodu
  isTaxable: boolean; // Vergiye tabi olup olmadığı
  taxExemptionReason?: string; // Vergi muafiyeti nedeni
  rksvProductType: RksvProductType; // RKSV ürün tipi

  // Backend catalog endpoint'inden gelen ek field'lar
  productCategory?: string; // Backend'de ProductCategory olarak map edildi
  categoryId?: string; // Backend'de CategoryId olarak map edildi
  categoryIcon?: string | null;
  categoryColor?: string | null;
  /**
   * Modifier groups from catalog. Phase D PR-C: catalog returns groups with empty modifiers; use .products only.
   */
  modifierGroups?: ModifierGroupDto[];
}

export interface ProductCategory {
  id: string;
  name: string;
  icon?: string | null;
  color?: string | null;
  sortOrder?: number;
  vatRate?: number;
  key?: string;
  description?: string;
  isActive?: boolean;
}

// Sayfalama response interface'i
export interface PaginatedResponse<T> {
  items: T[];
  pagination: {
    pageNumber: number;
    pageSize: number;
    totalCount: number;
    totalPages: number;
  };
}

// ❌ REMOVED: UpdateStockRequest, CreateProductRequest, UpdateProductRequest - kullanılmıyor

/**
 * Tüm aktif ürünleri getir (sayfalama ile)
 * @param pageNumber Sayfa numarası (varsayılan: 1)
 * @param pageSize Sayfa boyutu (varsayılan: 20)
 * @returns Sayfalanmış ürün listesi
 */
// Sunucudan gelen Product'ı frontend tipine dönüştür (PascalCase -> camelCase)
const mapProduct = (p: any): Product => ({
  id: p.Id ?? p.id,
  name: p.Name ?? p.name,
  nameDe: p.NameDe ?? p.nameDe ?? null,
  nameEn: p.NameEn ?? p.nameEn ?? null,
  nameTr: p.NameTr ?? p.nameTr ?? null,
  description: p.Description ?? p.description,
  descriptionDe: p.DescriptionDe ?? p.descriptionDe ?? null,
  descriptionEn: p.DescriptionEn ?? p.descriptionEn ?? null,
  descriptionTr: p.DescriptionTr ?? p.descriptionTr ?? null,
  price: p.Price ?? p.price,
  stockQuantity: p.StockQuantity ?? p.stockQuantity,
  minStockLevel: p.MinStockLevel ?? p.minStockLevel,
  unit: p.Unit ?? p.unit,
  durationMinutes: p.DurationMinutes ?? p.durationMinutes ?? null,
  staffId: p.StaffId ?? p.staffId ?? null,
  imeiTracked: Boolean(p.ImeiTracked ?? p.imeiTracked),
  isTicket: Boolean(p.IsTicket ?? p.isTicket),
  hasVariants: Boolean(p.HasVariants ?? p.hasVariants),
  barcode: p.Barcode ?? p.barcode ?? null,
  category: p.Category ?? p.category,
  taxType: p.TaxType ?? p.taxType,
  isActive: p.IsActive ?? p.isActive,
  imageUrl: p.ImageUrl ?? p.imageUrl,
  createdAt: p.CreatedAt ?? p.createdAt,
  updatedAt: p.UpdatedAt ?? p.updatedAt,
  cost: p.Cost ?? p.cost,
  taxRate: p.TaxRate ?? p.taxRate,
  isFiscalCompliant: p.IsFiscalCompliant ?? p.isFiscalCompliant,
  fiscalCategoryCode: p.FiscalCategoryCode ?? p.fiscalCategoryCode,
  isTaxable: p.IsTaxable ?? p.isTaxable,
  taxExemptionReason: p.TaxExemptionReason ?? p.taxExemptionReason,
  rksvProductType: p.RksvProductType ?? p.rksvProductType,
  // Backend catalog endpoint'inden gelen field'lar
  productCategory: p.ProductCategory ?? p.productCategory,
  categoryId: p.CategoryId ?? p.categoryId,
  categoryIcon: p.CategoryIcon ?? p.categoryIcon ?? null,
  categoryColor: p.CategoryColor ?? p.categoryColor ?? null,
});

/** Maps API modifier group to DTO. Phase D PR-C: POS endpoints return modifier groups with empty modifiers; use .products only. */
const mapModifierGroup = (g: any): ModifierGroupDto => ({
  id: g.Id ?? g.id,
  name: g.Name ?? g.name,
  minSelections: g.MinSelections ?? g.minSelections ?? 0,
  maxSelections: g.MaxSelections ?? g.maxSelections ?? undefined,
  isRequired: g.IsRequired ?? g.isRequired ?? false,
  sortOrder: g.SortOrder ?? g.sortOrder ?? 0,
  isActive: g.IsActive ?? g.isActive ?? true,
  modifiers: [],
  products: Array.isArray(g.Products ?? g.products)
    ? (g.Products ?? g.products).map((p: any) => ({
        productId: p.ProductId ?? p.productId,
        productName: p.ProductName ?? p.productName ?? '',
        nameDe: p.NameDe ?? p.nameDe ?? null,
        nameEn: p.NameEn ?? p.nameEn ?? null,
        nameTr: p.NameTr ?? p.nameTr ?? null,
        price: Number(p.Price ?? p.price ?? 0),
        taxType: p.TaxType ?? p.taxType ?? 1,
        sortOrder: p.SortOrder ?? p.sortOrder ?? 0,
      }))
    : [],
});

const unwrapData = <T>(resp: any): T => {
  if (!resp) return [] as unknown as T;
  if (Array.isArray(resp)) return resp as T;
  if (Array.isArray(resp?.data)) return resp.data as T;
  if (Array.isArray(resp?.items)) return resp.items as T;
  return [] as unknown as T;
};

function unwrapProduct(resp: unknown): Record<string, unknown> | null {
  const body = (resp as { data?: unknown })?.data ?? resp;
  if (!body || typeof body !== 'object') return null;
  const record = body as Record<string, unknown>;
  const nested = record.data;
  if (nested && typeof nested === 'object' && !Array.isArray(nested)) {
    return nested as Record<string, unknown>;
  }
  if ('id' in record || 'Id' in record) return record;
  return null;
}

/** Active catalog product for a scanned barcode. Does not log the code. */
export const getProductByBarcode = async (barcode: string): Promise<Product> => {
  const resp = await apiClient.get<unknown>(API_PATHS.PRODUCT.BY_BARCODE(barcode));
  const raw = unwrapProduct(resp);
  if (!raw) {
    throw new Error('PRODUCT_NOT_FOUND');
  }
  return mapProduct(raw);
};

export const getAllProducts = async (
  // Parametreler geriye dönük uyumluluk için tutuluyor ancak kullanılmıyor
  pageNumber: number = 1,
  pageSize: number = 20
): Promise<Product[]> => {
  try {
    const resp = await apiClient.get<any>(API_PATHS.PRODUCT.ALL);
    const arr = unwrapData<any[]>(resp);
    return arr.map(mapProduct);
  } catch (error) {
    const apiError = handleAPIError(error);
    console.error('Error fetching all products:', apiError);
    throw new Error(ErrorMessages.PRODUCTS_LOAD_FAILED);
  }
};

/**
 * Ana sayfa için tüm aktif ürünleri getir (kategori bazlı gruplandırılmış)
 * @returns Kategori bazlı gruplandırılmış ürünler
 */
export const getActiveProductsForHomePage = async (): Promise<
  {
    category: string;
    products: Product[];
  }[]
> => {
  try {
    const resp = await apiClient.get<any>(API_PATHS.PRODUCT.ACTIVE);
    const arr = unwrapData<any[]>(resp);
    // Backend grouped format olabilir: { Category, Products }
    return arr.map((g) => ({
      category: g.Category ?? g.category,
      products: (g.Products ?? g.products ?? []).map(mapProduct),
    }));
  } catch (error) {
    const apiError = handleAPIError(error);
    console.error('Error fetching active products for home page:', apiError);
    throw new Error(ErrorMessages.PRODUCTS_LOAD_FAILED);
  }
};

const mapCatalogCategory = (c: unknown): ProductCategory => {
  if (typeof c === 'string') {
    return { id: c, name: c };
  }
  const row = (c ?? {}) as Record<string, unknown>;
  return {
    id: String(row.Id ?? row.id ?? ''),
    name: String(row.Name ?? row.name ?? ''),
    key: String(row.Key ?? row.key ?? ''),
    icon: (row.Icon ?? row.icon) as string | null | undefined,
    color: (row.Color ?? row.color) as string | null | undefined,
    sortOrder: Number(row.SortOrder ?? row.sortOrder ?? 0),
    vatRate: Number(row.VatRate ?? row.vatRate ?? 0),
  };
};

/**
 * Tüm kategorileri getir - Cache ile optimize edilmiş
 * @returns Kategori listesi (icon/color included)
 */
export const getAllCategories = async (): Promise<ProductCategory[]> => {
  try {
    if (productCache.categories && !productCache.isExpired()) {
      safeLog('📦 Returning categories from cache');
      return productCache.categories;
    }

    safeLog('🔄 Fetching categories from API...');
    const resp = await apiClient.get<any>(API_PATHS.PRODUCT.CATEGORIES);
    const raw = unwrapData<unknown[]>(resp);
    const categories = (Array.isArray(raw) ? raw : []).map(mapCatalogCategory);

    productCache.categories = categories;
    productCache.lastFetch = Date.now();

    safeLog(`✅ Fetched ${categories.length} categories and updated cache`);
    return categories;
  } catch (error) {
    console.error('Error fetching all categories:', error);
    throw new Error('Failed to load categories');
  }
};

/** Thrown when `/pos/catalog` must not be sent because the POS session has no access token. */
export class CatalogAuthRequiredError extends Error {
  constructor() {
    super('CATALOG_AUTH_REQUIRED');
    this.name = 'CatalogAuthRequiredError';
  }
}

// Katalog endpoint'i: kategorileri ID'lerle ve ürünleri categoryId ile döndürür
export const getProductCatalog = async (): Promise<{
  categories: ProductCategory[];
  products: (Product & { categoryId?: string })[];
}> => {
  const token = await sessionManager.getAccessToken();
  if (!token) {
    throw new CatalogAuthRequiredError();
  }

  try {
    safeLog('🔄 Fetching product catalog...');
    const resp = await apiClient.get<any>(API_PATHS.PRODUCT.CATALOG);

    // Response format kontrolü - SuccessResponse sarmalaması olabilir
    let data = resp;
    if (resp?.data) {
      data = resp.data; // SuccessResponse format
    }

    safeLog('📦 Catalog response received:', {
      hasData: !!data,
      hasCategories: !!data?.Categories,
      hasProducts: !!data?.Products,
      categoriesCount: data?.Categories?.length || 0,
      productsCount: data?.Products?.length || 0,
    });

    const categories = (data?.Categories ?? data?.categories ?? []).map(mapCatalogCategory);

    const productsRaw = data?.Products ?? data?.products ?? [];
    const products = productsRaw.map((p: any) => ({
      ...mapProduct(p),
      categoryId: p.CategoryId ?? p.categoryId,
      modifierGroups: Array.isArray(p.ModifierGroups ?? p.modifierGroups)
        ? (p.ModifierGroups ?? p.modifierGroups).map(mapModifierGroup)
        : [],
    }));

    safeLog(`✅ Catalog loaded: ${categories.length} categories, ${products.length} products`);
    return { categories, products };
  } catch (error) {
    console.error('❌ Error fetching product catalog:', error);
    const apiError = handleAPIError(error);
    throw new Error(`Failed to load catalog: ${apiError.message}`);
  }
};

/**
 * Kategoriye göre ürünleri getir
 * @param categoryName Kategori adı
 * @returns Kategori ürünleri
 */
export const getProductsByCategory = async (categoryName: string): Promise<Product[]> => {
  try {
    if (!categoryName || categoryName.trim() === '') {
      throw new Error('Category name cannot be empty');
    }
    const resp = await apiClient.get<any>(API_PATHS.PRODUCT.CATEGORY(categoryName));
    const arr = unwrapData<any[]>(resp);
    return arr.map(mapProduct);
  } catch (error) {
    console.error('Error fetching products by category:', error);
    throw new Error('Failed to load category products');
  }
};

// ❌ REMOVED: getProductsByStockStatus - kullanılmıyor

// ❌ REMOVED: getProductById - kullanılmıyor

/**
 * Ürün arama (çoklu kriter ile)
 * @param searchParams Arama parametreleri
 * @returns Arama sonuçları
 */
export const searchProducts = async (searchParams: {
  name?: string;
  category?: string;
}): Promise<Product[]> => {
  try {
    const params = new URLSearchParams();
    if (searchParams.name) params.append('name', searchParams.name);
    if (searchParams.category) params.append('category', searchParams.category);

    const resp = await apiClient.get<any>(`${API_PATHS.PRODUCT.SEARCH}?${params.toString()}`);
    const arr = unwrapData<any[]>(resp);
    return arr.map(mapProduct);
  } catch (error) {
    console.error('Error searching products:', error);
    throw new Error('Product search failed');
  }
};

// ❌ REMOVED: createProduct - kullanılmıyor (sadece example'da var)

// ❌ REMOVED: updateProduct - kullanılmıyor

// ❌ REMOVED: updateProductStock - kullanılmıyor

// ❌ REMOVED: deleteProduct - kullanılmıyor

// ❌ REMOVED: getProductCount - kullanılmıyor

// ❌ REMOVED: productExists - kullanılmıyor

// Vergi oranını hesapla
export const getTaxRate = (taxType: TaxType): number => {
  switch (taxType) {
    case TaxTypes.Standard:
      return 20.0;
    case TaxTypes.Reduced:
      return 10.0;
    case TaxTypes.Special:
      return 13.0;
    case TaxTypes.Exempt:
      return 0.0;
    default:
      return 20.0;
  }
};

// RKSV validation fonksiyonları
export const isValidTaxType = (taxType: string): taxType is TaxType => {
  return Object.values(TaxTypes).includes(taxType as TaxType);
};

export const isValidRksvProductType = (rksvType: string): rksvType is RksvProductType => {
  return Object.values(RksvProductTypes).includes(rksvType as RksvProductType);
};

// Vergi tutarını hesapla
export const calculateTaxAmount = (price: number, taxType: TaxType): number => {
  const taxRate = getTaxRate(taxType);
  return (price * taxRate) / 100;
};

// Cache temizleme fonksiyonu
export const clearProductCache = () => {
  productCache.clear();
  safeLog('🧹 Product cache cleared');
};

// Geriye uyumluluk için eski fonksiyonları koru
export const getProducts = getAllProducts;
export const getActiveProducts = getActiveProductsForHomePage;
