# FreeConvert API Examples - C# (.NET 10)

These examples are [file-based apps](https://learn.microsoft.com/dotnet/core/whats-new/dotnet-10/sdk#file-based-apps) —
each `.cs` file declares its own NuGet packages via `#:package` directives and runs directly, with
no `.csproj` and no build script.

## Setup

1. **Install the .NET 10 SDK**
   [https://dotnet.microsoft.com/download](https://dotnet.microsoft.com/download)

2. Update the env values in `.env`

3. Run an example (from this directory — packages restore automatically on first run):

    ```bash
    dotnet run 01-tasks-and-jobs.cs
    ```
