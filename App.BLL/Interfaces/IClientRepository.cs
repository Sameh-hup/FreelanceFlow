using App.DAL.Entities;

namespace App.BLL.Interfaces;

public interface IClientRepository : IRepository<Client>
{
    Task<List<Client>> GetClientsByFreelancerIdAsync(string freelancerId, string? search = null);
    Task<Client?> GetClientWithProjectsAsync(int clientId, string freelancerId);
}
