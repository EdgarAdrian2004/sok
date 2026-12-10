using SOK.Domain.Entities;

namespace SOK.Domain.Abstractions;

/// <summary>
/// Contrato de persistencia para los perfiles de optimización.
/// </summary>
public interface IProfileRepository
{
    Task<IReadOnlyList<Profile>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Profile?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Profile?> GetByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<int> AddAsync(Profile profile, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserta el perfil y todos sus ajustes en una sola transacción. Si un
    /// ajuste falla, no queda ningún registro parcial.
    /// </summary>
    Task<int> AddWithSettingsAsync(
        Profile profile,
        IReadOnlyList<ProfileSetting> settings,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(Profile profile, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
