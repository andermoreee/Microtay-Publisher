namespace Microtay.Tests;

static class TestPaths
{
    public static string RepoRoot { get; } = FindRoot();
    public static string Corpus(string sub) => Path.Combine(RepoRoot, "tests", "corpus", sub);

    static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Microtay.sln")) || File.Exists(Path.Combine(d.FullName, "Microtay.slnx"))) return d.FullName;
        throw new DirectoryNotFoundException("repository root (Microtay.sln) not found");
    }
}
