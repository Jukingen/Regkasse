using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore.Storage;

namespace KasseAPI_Final.Services
{
    public interface ITseService
    {
        Task<TseStatus> GetTseStatusAsync();
        Task<TseDevice> GetTseDeviceAsync(string deviceId);
        Task<bool> ConnectTseDeviceAsync(string deviceId);
        Task<bool> DisconnectTseDeviceAsync(string deviceId);
        /// <param name="cashRegisterId">Cash register UUID.</param>
        /// <param name="invoiceNumber">Fiscal receipt number.</param>
        /// <param name="totalAmount">Signed gross amount.</param>
        /// <param name="registerNumber">Fiscal Kassen-ID string (CashRegister.RegisterNumber), not the UUID.</param>
        /// <param name="prevSignatureValue">Previous chain value. Null starts a new chain.</param>
        /// <param name="timestamp">Signature time. Null uses the service clock.</param>
        /// <param name="taxDetailsJson">Tax breakdown JSON. Null when the caller has no breakdown.</param>
        /// <param name="dbTransaction">When set, signature + chain update participate in this transaction (caller commits). Required for atomic payment/reversal with receipt persistence.</param>
        Task<TseSignatureResult> CreateInvoiceSignatureAsync(Guid cashRegisterId, string invoiceNumber, decimal totalAmount, string registerNumber, string? prevSignatureValue = null, DateTime? timestamp = null, string? taxDetailsJson = null, IDbContextTransaction? dbTransaction = null);
        /// <param name="cashRegisterId">Cash register UUID.</param>
        /// <param name="registerNumber">Fiscal Kassen-ID string (CashRegister.RegisterNumber), not the UUID.</param>
        /// <param name="closingDate">Closing timestamp.</param>
        /// <param name="totalAmount">Closing gross total.</param>
        /// <param name="transactionCount">Number of transactions in the closing.</param>
        /// <param name="dbTransaction">When set, closing signature + chain enlist in the caller TX (atomic with DailyClosing row persistence).</param>
        Task<string> CreateDailyClosingSignatureAsync(Guid cashRegisterId, string registerNumber, DateTime closingDate, decimal totalAmount, int transactionCount, IDbContextTransaction? dbTransaction = null);
        Task<string> CreateMonthlyClosingSignatureAsync(Guid cashRegisterId, string registerNumber, DateTime closingDate, decimal totalAmount, int transactionCount, IDbContextTransaction? dbTransaction = null);
        Task<string> CreateYearlyClosingSignatureAsync(Guid cashRegisterId, string registerNumber, DateTime closingDate, decimal totalAmount, int transactionCount, IDbContextTransaction? dbTransaction = null);
        Task<bool> ValidateTseSignatureAsync(string signature);
        Task<TseCertificateInfo> GetTseCertificateInfoAsync(string deviceId);
        Task<bool> BackupTseDataAsync(string deviceId);
        Task<bool> RestoreTseDataAsync(string deviceId, byte[] backupData);

        // Yeni metodlar
        Task<TseStatus> GetDeviceStatusAsync();
        Task<bool> CancelInvoiceSignatureAsync(string signature);
    }

    public class TseStatus
    {
        public bool IsConnected { get; set; }
        public bool IsReady { get; set; } // TSE cihazı hazır mı
        public string DeviceId { get; set; } = string.Empty;
        public string SerialNumber { get; set; } = string.Empty;
        public bool IsOperational { get; set; }
        public bool CanCreateInvoices { get; set; }
        public string Status { get; set; } = string.Empty; // Connected, Disconnected, Error, Maintenance
        public DateTime LastConnectionTime { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public class TseCertificateInfo
    {
        public string CertificateNumber { get; set; } = string.Empty;
        public DateTime ValidFrom { get; set; }
        public DateTime ValidUntil { get; set; }
        public string Issuer { get; set; } = string.Empty;
        public bool IsValid { get; set; }
        public string Status { get; set; } = string.Empty; // Valid, Expired, Revoked
    }

    public record TseSignatureResult(
        string CompactJws,
        string PrevSignatureValueUsed,
        string? CertificateThumbprint = null,
        string? FiskalyQrCodeData = null,
        string SigningProvider = "local");
}
