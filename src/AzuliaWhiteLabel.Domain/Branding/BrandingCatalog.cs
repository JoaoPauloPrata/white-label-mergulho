namespace AzuliaWhiteLabel.Domain.Branding;

/// <summary>Modules whose display label a tenant may rename (task 013). The key never changes routes or permissions.</summary>
public enum ModuleKey
{
    Dashboard,
    Students,
    Schedule,
    Evaluations,
    Library,
    FamilyContent,
    Team,
    Wall,
    Settings,
    Integrations
}

/// <summary>Domain terms a tenant may rename (task 018).</summary>
public enum TermKey
{
    Student,
    ClassGroup,
    Level,
    Lesson,
    Teacher,
    Coordinator,
    Manager,
    School,
    Location,
    Audience,
    Evaluation,
    Competency,
    Guardian
}

public enum GrammaticalGender
{
    Masculine,
    Feminine
}

/// <param name="Singular">Lowercase as it appears mid-sentence ("turma"); markers capitalize when asked.</param>
public sealed record Term(string Singular, string Plural, GrammaticalGender Gender);

public enum RadiusPreset
{
    Square,
    Medium,
    Rounded
}

/// <summary>Neutral defaults (escopo-funcional §7) and the closed lists of the brand contract (guide 08 §3).</summary>
public static class BrandingCatalog
{
    public const int MaxProductNameLength = 60;
    public const int MaxLabelLength = 40;

    /// <summary>
    /// Fonts a tenant may pick. Only the system stack until the product identity defines the list
    /// (guide 08 §7): adding a family here also requires loading it in the frontend.
    /// </summary>
    public static readonly IReadOnlyList<string> AllowedFonts = ["system"];

    public static readonly IReadOnlyDictionary<ModuleKey, string> DefaultModuleLabels = new Dictionary<ModuleKey, string>
    {
        [ModuleKey.Dashboard] = "Painel",
        [ModuleKey.Students] = "Alunos e turmas",
        [ModuleKey.Schedule] = "Agenda",
        [ModuleKey.Evaluations] = "Avaliações",
        [ModuleKey.Library] = "Biblioteca",
        [ModuleKey.FamilyContent] = "Conteúdo para famílias",
        [ModuleKey.Team] = "Equipe",
        [ModuleKey.Wall] = "Mural",
        [ModuleKey.Settings] = "Configurações",
        [ModuleKey.Integrations] = "Integrações"
    };

    public static readonly IReadOnlyDictionary<TermKey, Term> DefaultTerms = new Dictionary<TermKey, Term>
    {
        [TermKey.Student] = new("aluno", "alunos", GrammaticalGender.Masculine),
        [TermKey.ClassGroup] = new("turma", "turmas", GrammaticalGender.Feminine),
        [TermKey.Level] = new("nível", "níveis", GrammaticalGender.Masculine),
        [TermKey.Lesson] = new("aula", "aulas", GrammaticalGender.Feminine),
        [TermKey.Teacher] = new("professor", "professores", GrammaticalGender.Masculine),
        [TermKey.Coordinator] = new("coordenador", "coordenadores", GrammaticalGender.Masculine),
        [TermKey.Manager] = new("gestor", "gestores", GrammaticalGender.Masculine),
        [TermKey.School] = new("escola", "escolas", GrammaticalGender.Feminine),
        [TermKey.Location] = new("local", "locais", GrammaticalGender.Masculine),
        [TermKey.Audience] = new("público", "públicos", GrammaticalGender.Masculine),
        [TermKey.Evaluation] = new("avaliação", "avaliações", GrammaticalGender.Feminine),
        [TermKey.Competency] = new("competência", "competências", GrammaticalGender.Feminine),
        [TermKey.Guardian] = new("responsável", "responsáveis", GrammaticalGender.Masculine)
    };
}
