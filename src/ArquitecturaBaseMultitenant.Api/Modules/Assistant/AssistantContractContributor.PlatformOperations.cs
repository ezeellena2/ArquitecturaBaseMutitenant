using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

/// <summary>El contrato de «Funcionamiento», la configuración operativa de Plataforma.</summary>
internal sealed partial class AssistantContractContributor
{
    private const string OperationsPath = "/api/platform/assistant/operations";

    private const string OperationsDescription = "Modelo por tarea, transcripción de audios, tiempos y subidas. Se lee de la base sin reiniciar; hasStoredPolicy=false indica que rigen los valores de arranque y que una tarea sin modelo sigue apagada. Desde el primer PUT, null toma el modelo general. evaluated*ModelId es el modelo que pasó los casos de evaluación de esa tarea; elegir otro se permite y la pantalla lo avisa. speechApiKey solo en replace: nunca sale en respuestas, auditoría ni logs. PUT exige motivo, versión y confirmación de identidad reciente.";

    private static bool IsOperations(string path) => path == OperationsPath;

    private static bool AppliesToOperations(string code, HttpMethod method) => code == AssistantErrors.ModelNotAllowed.Code && method == HttpMethod.Put;

    private static IEnumerable<(string Field, string Key)> OperationsFields(HttpMethod method)
    {
        if (method != HttpMethod.Put) yield break;
        yield return ("version", "VersionRequired");
        foreach (var field in new[] { "authoringModelId", "channelModelId", "documentModelId" }) yield return (field, "IdsInvalid");
        yield return ("speechModel", "Required");
        yield return ("speechModel", "SpeechModelUnsupported");
        foreach (var field in new[] { "turnTimeoutSeconds", "providerTimeoutSeconds", "uploadConcurrencyLimit", "uploadQueueLimit",
            "uploadQueuePerOrganization", "uploadBodyTimeoutSeconds" }) yield return (field, "LimitsInvalid");
        yield return ("speechKeyAction", "SelectionInvalid");
        foreach (var key in new[] { "KeyUnexpected", "KeyTooLong", "KeyInvalid" }) yield return ("speechApiKey", key);
        yield return ("reason", "Required");
    }
}
