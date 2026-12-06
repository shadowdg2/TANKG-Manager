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

/// <summary>
/// Exceção lançada quando o arquivo de áudio possui extensão ou formato não suportado.
/// </summary>
public sealed class UnsupportedAudioFormatException : Exception
{
    public UnsupportedAudioFormatException(string message) : base(message) { }

    public UnsupportedAudioFormatException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>
/// Exceção lançada quando o arquivo de áudio não existe ou não pode ser lido.
/// </summary>
public sealed class AudioFileAccessException : Exception
{
    public AudioFileAccessException(string message) : base(message) { }

    public AudioFileAccessException(string message, Exception innerException)
        : base(message, innerException) { }
}
