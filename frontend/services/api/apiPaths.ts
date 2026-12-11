/**
 * Centralized API endpoint paths — MUST match swagger.json / backend route attributes exactly.
 *
 * Rule: Never hardcode endpoint path strings elsewhere. Import from here.
 * Canonical POS surfaces live under /pos/*.
 */
export const API_PATHS = {
  PRODUCT: {
    /** GET - Paginated active products */
    LIST: '/pos',
    /** GET - All active products without pagination */
    ALL: '/pos/all',
    /** GET - Catalog: categories with IDs + products with categoryId */
    CATALOG: '/pos/catalog',
    /** GET - Active products grouped by category */
    ACTIVE: '/pos/active',
    /** GET - All unique category names */
    CATEGORIES: '/pos/categories',
    /** GET - Products filtered by category name */
    CATEGORY: (name: string) => `/pos/category/${encodeURIComponent(name)}`,
    /** GET - Search products by name/category query params */
    SEARCH: '/pos/search',
    /** GET/PUT - Single product by ID */
    BY_ID: (id: string) => `/pos/${id}`,
    /** GET - Product modifier groups (Extra Zutaten) */
    MODIFIER_GROUPS: (id: string) => `/pos/${id}/modifier-groups`,
    /** GET/POST - IMEI stock for an IMEI-tracked product */
    IMEIS: (id: string) => `/pos/products/${id}/imeis`,
    VARIANTS: (id: string) => `/pos/products/${id}/variants`,
    /** GET - Active product by barcode (retail scan). */
    BY_BARCODE: (barcode: string) => `/pos/products/by-barcode/${encodeURIComponent(barcode)}`,
    /** GET - Lodging rooms for beherbergung */
    ROOMS: '/pos/rooms',
    /** GET/POST - Guest folios for beherbergung */
    FOLIOS: '/pos/folios',
    FOLIO: (id: string) => `/pos/folios/${id}`,
    FOLIO_CHARGE: (id: string) => `/pos/folios/${id}/charge`,
    FOLIO_MOVE_ROOM: (id: string) => `/pos/folios/${id}/move-room`,
    FOLIO_STAGE_CHECKOUT: (id: string) => `/pos/folios/${id}/stage-checkout`,
    FOLIO_ITEMS: (id: string) => `/pos/folios/${id}/items`,
    ROOM: (id: string) => `/pos/rooms/${id}`,
    /** PUT - Update product stock */
    STOCK: (id: string) => `/pos/stock/${id}`,
    /** GET - Debug: categories and products info */
    DEBUG: '/pos/debug/categories-products',
  },
  COMPANY: {
    /** GET - RKSV §8 company header for receipts (tenant-scoped; alias: /pos/company-profile) */
    INFO: '/pos/company',
  },
  PUBLIC_ONLINE_ORDERS: {
    /** GET - Anonymous order status (?tenant=&orderNumber=&phone=) */
    STATUS: '/public/online-orders/status',
  },
  PUBLIC_CUSTOMER: {
    /** GET - Customer portal dashboard (?tenant=&phone=) */
    DASHBOARD: '/public/customer/dashboard',
  },
  PUBLIC_TENANTS: {
    /** GET - Public tenant profile by slug */
    BY_SLUG: (slug: string) => `/public/tenants/${encodeURIComponent(slug)}`,
    /** GET - Live menu for website / customer app */
    MENU: (slug: string) => `/public/tenants/${encodeURIComponent(slug)}/menu`,
  },
  POS_TABLES: {
    /** GET - Effective table layout (tenant default merged with the cashier's overrides). */
    EFFECTIVE: '/pos/tables',
    /** PUT / DELETE - The signed-in cashier's personal layout. */
    LAYOUT: '/pos/tables/layout',
  },
  POS_RECEIPTS: {
    /** GET - Last receipts for the current cash register (alias) */
    LIST: '/pos/receipts',
    /** GET - Last receipts for the current cash register */
    RECENT: '/pos/receipts/recent',
    /** GET - Receipt detail (tenant + register scoped) */
    BY_ID: (id: string) => `/pos/receipts/${encodeURIComponent(id)}`,
    /** GET - Nachdruck payload (no new fiscal receipt) */
    REPRINT: (id: string) => `/pos/receipts/${encodeURIComponent(id)}/reprint`,
    /** POST - Belegliste storno (Fiskaly CANCELLATION) */
    CANCEL: (id: string) => `/pos/receipts/${encodeURIComponent(id)}/cancel`,
  },
} as const;
