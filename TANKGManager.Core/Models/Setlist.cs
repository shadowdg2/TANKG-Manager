namespace TANKGManager.Core.Models;

/// <summary>
/// Representa uma playlist interna (Setlist) criada pelo usuário.
/// </summary>
public sealed class Setlist
{
    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset CreatedAt { get; }

    public Setlist(Guid id, string name, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("O Id da setlist não pode ser vazio.", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("O nome da setlist é obrigatório.", nameof(name));

        Id = id;
        Name = name.Trim();
        CreatedAt = createdAt;
    }
}
