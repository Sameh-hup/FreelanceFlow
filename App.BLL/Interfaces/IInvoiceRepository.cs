using App.DAL.Entities;

namespace App.BLL.Interfaces;

public interface IInvoiceRepository : IRepository<Invoice>
{
    Task<List<Invoice>> GetInvoicesByFreelancerIdAsync(string freelancerId, string? search = null);
    Task<Invoice?> GetInvoiceWithPaymentsAsync(int invoiceId);
    Task<List<Invoice>> GetInvoicesByClientIdAsync(int clientId);
    Task<Invoice?> GetInvoiceForClientAsync(int invoiceId, int clientId);
}
