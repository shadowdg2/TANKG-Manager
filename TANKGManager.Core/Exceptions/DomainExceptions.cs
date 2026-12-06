namespace TANKGManager.Core.Exceptions;

/// <summary>
/// Exceção lançada quando há tentativa de inserir ou atualizar um registro duplicado.
/// </summary>
public sealed class DuplicateEntityException : Exception
{
    public DuplicateEntityException(string message) : base(message) { }

    public DuplicateEntityException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>
/// Exceção lançada quando uma entidade referenciada não existe no armazenamento.
/// </summary>
public sealed class EntityNotFoundException : Exception
{
    public EntityNotFoundException(string message) : base(message) { }
}
