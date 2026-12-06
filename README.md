# TANK-G Manager

Aplicativo desktop para Windows (C# / .NET 10 / WPF) que combina um reprodutor de músicas locais com automação MIDI (Program Change) para a pedaleira **TANK-G**.

## Pré-requisitos

- Windows 10 ou 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Estrutura da Solução

- `TANKGManager.App` — Aplicação WPF e interface do usuário.
- `TANKGManager.Core` — Modelos de domínio e regras de negócio.
- `TANKGManager.Infrastructure` — Persistência (SQLite), leitura de metadados e serviços externos (áudio/MIDI).
- `TANKGManager.Tests` — Testes automatizados (xUnit).

## Como Executar

```powershell
# Restaurar dependências e compilar
dotnet build

# Executar testes automatizados
dotnet test

# Iniciar o aplicativo WPF
dotnet run --project TANKGManager.App
```

## Documentação

Consulte o arquivo [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) para o contexto completo, requisitos, arquitetura e plano de desenvolvimento por etapas.
