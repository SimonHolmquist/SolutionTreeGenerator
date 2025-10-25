using Microsoft.Build.Locator; // Para encontrar MSBuild
using Microsoft.CodeAnalysis; // Roslyn
using Microsoft.CodeAnalysis.CSharp.Syntax; // Para nodos de C# (clases, etc.)
using Microsoft.CodeAnalysis.MSBuild; // Para trabajar con soluciones y proyectos
using System.CommandLine; // CLI moderno para .NET
using System.Text;
class Program
{
    // Punto de entrada principal
    static async Task<int> Main(string[] args)
    {
        // 1. CONFIGURACIÓN DEL CLI (System.CommandLine)

        // Definimos el argumento principal: el archivo .sln
        // Usamos FileInfo y .ExistingOnly() para validar que el archivo exista.
        var slnArgument = new Argument<FileInfo>(
            name: "solutionFile",
            description: "Ruta al archivo .sln de la solución.")
            .ExistingOnly();

        // Creamos el comando raíz (será 'mktree' cuando lo empaquetemos)
        var rootCommand = new RootCommand("Genera un árbol ASCII de la estructura de una solución .NET");
        rootCommand.AddArgument(slnArgument);

        // Asignamos el "manejador" (Handler).
        // Cuando el comando se ejecute, llamará a nuestro método ExecuteAsync
        rootCommand.SetHandler(ExecuteAsync, slnArgument);

        // System.CommandLine se encarga automáticamente de -h, --help, -v, --version

        // Invocamos el análisis de los argumentos
        return await rootCommand.InvokeAsync(args);
    }

    // 2. LÓGICA PRINCIPAL (El "Handler")
    private static async Task ExecuteAsync(FileInfo solutionFile)
    {
        Console.WriteLine($"Analizando {solutionFile.Name}...");

        // Registramos la instancia de MSBuild. Es un requisito para Roslyn.
        if (!MSBuildLocator.IsRegistered)
        {
            MSBuildLocator.RegisterDefaults();
        }

        var builder = new StringBuilder();
        using (var workspace = MSBuildWorkspace.Create())
        {
            // Abrimos la solución
            var solution = await workspace.OpenSolutionAsync(solutionFile.FullName, new ConsoleProgressReporter());
            builder.AppendLine($"🌳 {solutionFile.Name}");

            // Iteramos por cada proyecto en la solución
            var projects = solution.Projects.OrderBy(p => p.Name).ToList();
            for (int i = 0; i < projects.Count; i++)
            {
                var project = projects[i];
                bool isLastProject = (i == projects.Count - 1);
                await ProcessProjectAsync(project, builder, isLastProject);
            }
        }

        // Generamos el archivo .txt
        string outputFileName = Path.ChangeExtension(solutionFile.Name, ".txt");
        string outputPath = Path.Combine(Environment.CurrentDirectory, outputFileName);

        await File.WriteAllTextAsync(outputPath, builder.ToString());

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n¡Éxito! Árbol guardado en: {outputPath}");
        Console.ResetColor();
    }

    // 3. LÓGICA DE PROYECTO
    private static async Task ProcessProjectAsync(Project project, StringBuilder builder, bool isLastProject)
    {
        // Dibujamos el prefijo del árbol
        string projectPrefix = isLastProject ? "└── " : "├── ";
        builder.AppendLine($"{projectPrefix}📁 {project.Name}");

        // El prefijo para los hijos de este proyecto
        string docPrefix = isLastProject ? "    " : "│   ";

        // Iteramos por cada documento (.cs) en el proyecto
        var documents = project.Documents
                               .Where(d => d.SourceCodeKind == SourceCodeKind.Regular && d.Name.EndsWith(".cs"))
                               .OrderBy(d => d.Name)
                               .ToList();

        for (int i = 0; i < documents.Count; i++)
        {
            var document = documents[i];
            bool isLastDocument = (i == documents.Count - 1);
            await ProcessDocumentAsync(document, builder, docPrefix, isLastDocument);
        }
    }

    // 4. LÓGICA DE DOCUMENTO (AQUÍ ENCONTRAMOS LAS CLASES)
    private static async Task ProcessDocumentAsync(Document document, StringBuilder builder, string basePrefix, bool isLastDocument)
    {
        string docPrefix = isLastDocument ? "└── " : "├── ";
        builder.AppendLine($"{basePrefix}{docPrefix}📄 {document.Name}");

        // El prefijo para los hijos de este documento (las clases)
        string classPrefix = isLastDocument ? "    " : "│   ";

        // Usamos Roslyn para obtener el "Árbol de Sintaxis" del archivo C#
        var root = await document.GetSyntaxRootAsync();
        if (root == null) return;

        // Buscamos todos los nodos que sean declaraciones de tipos
        // (Clases, Interfaces, Structs, Enums, Records)
        var types = root.DescendantNodes()
                          .OfType<BaseTypeDeclarationSyntax>()
                          .ToList();

        for (int i = 0; i < types.Count; i++)
        {
            var typeNode = types[i];
            bool isLastType = (i == types.Count - 1);

            string typeIcon = GetTypeIcon(typeNode); // Helper para el ícono
            string typeName = typeNode.Identifier.Text;

            string typeLinePrefix = isLastType ? "└── " : "├── ";
            builder.AppendLine($"{basePrefix}{classPrefix}{typeLinePrefix}{typeIcon} {typeName}");
        }
    }

    // Helper para obtener un ícono según el tipo de nodo
    private static string GetTypeIcon(BaseTypeDeclarationSyntax typeNode)
    {
        return typeNode switch
        {
            ClassDeclarationSyntax => "[C]",
            InterfaceDeclarationSyntax => "[I]",
            StructDeclarationSyntax => "[S]",
            RecordDeclarationSyntax => "[R]",
            EnumDeclarationSyntax => "[E]",
            _ => "[?]"
        };
    }

    // Helper para mostrar el progreso en la consola mientras se carga la solución
    private class ConsoleProgressReporter : IProgress<ProjectLoadProgress>
    {
        public void Report(ProjectLoadProgress loadProgress)
        {
            var projectDisplay = Path.GetFileName(loadProgress.FilePath);
            if (loadProgress.Operation == ProjectLoadOperation.Resolve)
            {
                Console.WriteLine($"    Resolviendo: {projectDisplay}");
            }
        }
    }
}