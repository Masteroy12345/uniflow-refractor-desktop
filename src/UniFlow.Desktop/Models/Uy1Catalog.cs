namespace UniFlow.Desktop.Models;

public sealed record Uy1ProgramOption(string Id, string Name, IReadOnlyList<string> Levels)
{
    public override string ToString() => Name;
}

public sealed record Uy1FacultyOption(string Id, string Name, IReadOnlyList<Uy1ProgramOption> Programs)
{
    public override string ToString() => Name;
}

public sealed record Uy1UniversityOption(string Id, string Name, IReadOnlyList<Uy1FacultyOption> Faculties)
{
    public override string ToString() => Name;
}

public static class Uy1Catalog
{
    private static readonly string[] LmdFull = ["L1", "L2", "L3", "M1", "M2", "D1", "D2", "D3"];
    private static readonly string[] LToM2 = ["L1", "L2", "L3", "M1", "M2"];
    private static readonly string[] LicenceOnly = ["L1", "L2", "L3"];
    private static readonly string[] MasterOnly = ["M1", "M2"];
    private static readonly string[] L2ToD3 = ["L2", "L3", "M1", "M2", "D1", "D2", "D3"];

    public static readonly IReadOnlyList<Uy1UniversityOption> Universities =
    [
        new("uy1", "Université de Yaoundé I",
        [
            new("fs", "Faculté des Sciences (FS)",
            [
                new("ICT4D", "ICT4D — TIC pour le Développement (Licence Pro)", LicenceOnly),
                new("SIGL", "SIGL — Systèmes d’Information & Génie Logiciel (Master Pro)", MasterOnly),
                new("INF", "Informatique (Fondamentale)", LmdFull),
                new("MAT", "Mathématiques", LmdFull),
                new("PHY", "Physique", LmdFull),
                new("CHM", "Chimie (Organique & Inorganique)", LmdFull),
                new("BIOS", "Biosciences (Tronc commun)", LicenceOnly),
                new("BCH", "Biochimie", L2ToD3),
                new("BOA", "Biologie et Physiologie Animales", L2ToD3),
                new("BOV", "Biologie et Physiologie Végétales", L2ToD3),
                new("MCB", "Microbiologie", L2ToD3),
                new("STU", "Sciences de la Terre et de l’Univers (Géologie)", LmdFull),
                new("ENR", "Énergies Renouvelables", LicenceOnly),
            ]),
            new("falsh", "Faculté des Arts, Lettres et Sciences Humaines (FALSH)",
            [
                new("ANG", "Anglais et Études Anglophones", LmdFull),
                new("LMF", "Lettres Modernes Françaises", LmdFull),
                new("BIL", "Lettres Bilingues", LToM2),
                new("ALL", "Allemand", LToM2),
                new("ESP", "Espagnol", LToM2),
                new("HIS", "Histoire", LmdFull),
                new("GEO", "Géographie", LmdFull),
                new("SOC", "Sociologie", LmdFull),
                new("ANT", "Anthropologie", LmdFull),
                new("PHI", "Philosophie", LmdFull),
                new("PSY", "Psychologie", LmdFull),
                new("ART", "Arts et Archéologie", LToM2),
                new("AGP", "Archéologie et Gestion du Patrimoine", LToM2),
                new("APH", "Arts Plastiques et Histoire de l’Art", LToM2),
                new("ASC", "Arts du Spectacle et Cinématographie", LToM2),
                new("LLA", "Langues et Littératures Africaines", LToM2),
                new("LAL", "Langues Africaines et Linguistique", LToM2),
                new("LCC", "Langues et Cultures Camerounaises", LToM2),
                new("LCA", "Littératures et Civilisations Africaines", LToM2),
                new("SDL", "Sciences du Langage", LmdFull),
                new("COM", "Information et Communication", LToM2),
            ]),
            new("fmsb", "Faculté de Médecine et des Sciences Biomédicales (FMSB)",
            [
                new("MED", "Médecine Générale", ["L1", "L2", "L3", "M1", "M2", "D1", "D2"]),
                new("PHA", "Pharmacie", ["L1", "L2", "L3", "M1", "M2", "D1"]),
                new("ODO", "Odontostomatologie (Chirurgie Dentaire)", ["L1", "L2", "L3", "M1", "M2", "D1"]),
                new("SBM", "Sciences Biomédicales", LToM2),
                new("SPU", "Santé Publique", MasterOnly),
            ]),
            new("fse", "Faculté des Sciences de l’Éducation (FSE)",
            [
                new("SED", "Sciences de l’Éducation", LmdFull),
                new("CUR", "Curricula et Évaluation", LToM2),
                new("MEDU", "Management de l’Éducation", LToM2),
                new("DID", "Didactique des Disciplines", LToM2),
                new("ORI", "Orientation Scolaire et Professionnelle", LToM2),
                new("EFE", "Enseignements Fondamentaux en Éducation", MasterOnly),
                new("EDS", "Éducation Spécialisée", MasterOnly),
            ]),
            new("enspy", "École Nationale Supérieure Polytechnique de Yaoundé (ENSPY)",
            [
                new("GI", "Génie Informatique", LToM2),
                new("GTEL", "Génie des Télécommunications", LToM2),
                new("GC", "Génie Civil", LToM2),
                new("GE", "Génie Électrique", LToM2),
                new("GM", "Génie Mécanique", LToM2),
                new("GIND", "Génie Industriel", LToM2),
                new("AHN", "Arts et Humanités Numériques", LToM2),
                new("MSP", "Mathématiques et Sciences Physiques", LToM2),
            ]),
            new("ens", "École Normale Supérieure de Yaoundé (ENS)",
            [
                new("ENS-INF", "Informatique (DIPES)", LToM2),
                new("ENS-MAT", "Mathématiques (DIPES)", LToM2),
                new("ENS-PHY", "Physique (DIPES)", LToM2),
                new("ENS-CHM", "Chimie (DIPES)", LToM2),
                new("ENS-BIO", "Biologie (DIPES)", LToM2),
                new("ENS-BIL", "Lettres Bilingues (DIPES)", LToM2),
                new("ENS-LMF", "Lettres Modernes Françaises (DIPES)", LToM2),
                new("ENS-ANG", "Lettres Modernes Anglaises (DIPES)", LToM2),
                new("ENS-HIS", "Histoire (DIPES)", LToM2),
                new("ENS-GEO", "Géographie (DIPES)", LToM2),
                new("ENS-PHI", "Philosophie (DIPES)", LToM2),
                new("ENS-CO", "Conseillers d’Orientation (DIPCO)", MasterOnly),
            ]),
            new("iut-bois", "IUT du Bois de Mbalmayo",
            [
                new("GCB", "Génie Civil et Construction Bois", LicenceOnly),
                new("TIB", "Transformation Industrielle du Bois", LicenceOnly),
                new("EAB", "Ébénisterie et Ameublement", LicenceOnly),
                new("GEF", "Gestion Forestière et Environnement", LicenceOnly),
            ]),
        ]),
    ];
}
