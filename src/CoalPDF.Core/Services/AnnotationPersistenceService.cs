namespace CoalPDF.Core;

public static class AnnotationPersistenceService
{
    public static string PathFor(string pdf) => pdf + ".coalpdf.json";
    public static List<AnnotationItem> Load(string pdf) => JsonStore.Read<List<AnnotationItem>>(PathFor(pdf)) ??
        JsonStore.Read<List<AnnotationItem>>(pdf + ".nightpdf.json") ?? [];
    public static void Save(string pdf, List<AnnotationItem> annotations) => JsonStore.Write(PathFor(pdf), annotations);
}
