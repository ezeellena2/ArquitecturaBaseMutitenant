using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Arma el perfil <c>flow-static-7.3-r10</c>, comprueba límites en UTF-16 y el presupuesto de respuesta, normaliza el nombre único
/// del Flow en NFC (165), construye el <c>data</c> dinámico en el idioma del destinatario sin mapa vacío (T6 y T14) y mapea punteros de
/// error de Meta a preguntas sin exponer texto crudo de Meta (E14, §14 y B6).
/// </summary>
internal static partial class WhatsAppFlowBuilder
{
    public const string NumberPattern = "^-?(0|[1-9][0-9]*)([,.][0-9]+)?$";
    private const string YesNoDataKey = "sys_yes_no";
    private const string ContinueDataKey = "sys_continue";
    private const string AllowedNamePunctuation = "·.,;:-_()[]/+'\"&!?#%*=@«»…";

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static StructuredFormCheck Check(StructuredFormVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        var issues = new List<StructuredFormIssue>();

        if (version.Name.Length > WhatsAppFlowLimits.ScreenTitle)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "name", WhatsAppErrors.FlowTextTooLongCode,
                WhatsAppFlowLimits.ScreenTitle, version.Name.Length));
        }

        if (version.SubmitLabel.Length > WhatsAppFlowLimits.SubmitButton)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "submitLabel", WhatsAppErrors.FlowTextTooLongCode,
                WhatsAppFlowLimits.SubmitButton, version.SubmitLabel.Length));
        }

        if (version.Questions.Count > WhatsAppFlowLimits.MaxQuestions)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxQuestions, version.Questions.Count));
        }

        var screenStarts = PlanScreenStarts(version.Questions);
        var maximumComponents = 0;
        for (var i = 0; i < screenStarts.Count; i++)
        {
            var first = screenStarts[i];
            var isLast = i == screenStarts.Count - 1;
            var end = isLast ? version.Questions.Count : screenStarts[i + 1];
            var titleCount = version.Titles.Count(title => title.Start >= first && (isLast || title.Start < end));
            maximumComponents = Math.Max(maximumComponents, 1 + end - first + titleCount);
        }
        if (maximumComponents > WhatsAppFlowLimits.MaxScreenComponents)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxScreenComponents, maximumComponents));
        }

        for (var i = 0; i < version.Questions.Count; i++)
        {
            CheckQuestion(i, version.Questions[i], issues);
        }

        for (var i = 0; i < version.Titles.Count; i++)
        {
            var title = version.Titles[i];
            if (title.Text.Length > WhatsAppFlowLimits.SectionTitle)
            {
                issues.Add(new StructuredFormIssue(null, title.TitleId, null, $"titles.{i}.text",
                    WhatsAppErrors.FlowTextTooLongCode, WhatsAppFlowLimits.SectionTitle, title.Text.Length));
            }
        }

        var hasFiles = version.Questions.Any(IsFileQuestion);
        if (hasFiles && !WhatsAppFlowLimits.IsValidPickerFileSize(version.MaxFileBytes ?? WhatsAppFlowLimits.MaxPickerFileBytes))
        {
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowUnsupportedConfigurationCode));
        }
        var estimatedFiles = version.Questions.Where(IsFileQuestion).Sum(question => (long)(question.MaxFiles ?? 0));
        if (estimatedFiles > StructuredAnswerRules.MaxFilesPerResponse)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyFilesCode));
        }
        var responseLimit = hasFiles ? WhatsAppFlowLimits.MaxResponseBytesWithFiles : WhatsAppFlowLimits.MaxResponseBytes;
        if (EstimateWorstCaseResponseBytes(version.Questions) > responseLimit)
        {
            var firstTextIndex = FindFirstTextQuestionIndex(version.Questions);
            if (firstTextIndex >= 0)
            {
                issues.Add(new StructuredFormIssue(version.Questions[firstTextIndex].FieldId, null, null,
                    $"questions.{firstTextIndex}.maxLength", WhatsAppErrors.FlowResponseTooLargeCode));
            }
            else
            {
                issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowResponseTooLargeCode));
            }
        }

        if (issues.Count == 0)
        {
            var built = Build(version);
            if (built.FlowJsonUtf8.Length > WhatsAppFlowLimits.MaxFlowJsonBytes)
            {
                issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                    WhatsAppFlowLimits.MaxFlowJsonBytes, built.FlowJsonUtf8.Length));
            }
        }

        return issues.Count == 0 ? StructuredFormCheck.Valid : new StructuredFormCheck(issues);
    }

    public static WhatsAppBuiltFlow Build(StructuredFormVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var screenStarts = PlanScreenStarts(version.Questions);
        var screens = new JsonArray();
        var dataSchema = new JsonObject();
        var footerPayload = new JsonObject();
        var childTargets = new List<WhatsAppFlowChildTarget>(version.Questions.Count + version.Titles.Count + screenStarts.Count);
        var fieldEntries = new List<WhatsAppFlowFieldEntry>(version.Questions.Count);
        var maxFileBytes = version.Questions.Any(IsFileQuestion)
            ? version.MaxFileBytes ?? WhatsAppFlowLimits.MaxPickerFileBytes
            : (int?)null;
        var maxFileKiB = maxFileBytes.GetValueOrDefault() / WhatsAppFlowLimits.BytesPerKiB;

        var titlesByStart = version.Titles
            .Select((title, index) => (Title: title, Index: index))
            .GroupBy(entry => entry.Title.Start)
            .ToDictionary(group => group.Key, group => group.ToArray());

        for (var screenIndex = 0; screenIndex < screenStarts.Count; screenIndex++)
        {
            var id = ScreenId(screenIndex);
            var formChildren = new JsonArray();
            var isLast = screenIndex == screenStarts.Count - 1;
            var end = isLast ? version.Questions.Count : screenStarts[screenIndex + 1];
            var dataPrefix = screenIndex == 0 ? "data." : $"screen.{WhatsAppFlowLimits.ScreenId}.data.";
            for (var qIndex = screenStarts[screenIndex]; qIndex < end; qIndex++)
            {
                if (titlesByStart.TryGetValue(qIndex, out var precedingTitles))
                {
                    AddScreenTitles(formChildren, childTargets, precedingTitles, screenIndex);
                }

                var question = version.Questions[qIndex];
                var key = FieldKey(question.FieldId);
                formChildren.Add(BuildQuestionControl(question, key, dataSchema, dataPrefix, maxFileKiB));
                childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Question, qIndex, question.FieldId, null, screenIndex));
                footerPayload[key] = isLast ? $"${{form.{key}}}" : $"${{screen.{id}.form.{key}}}";
                fieldEntries.Add(BuildFieldEntry(question, key));
            }

            if (isLast)
            {
                // Cuando una versión tolerante trae títulos al final, permanecen en la última pantalla.
                foreach (var trailing in titlesByStart.Where(pair => pair.Key >= end).OrderBy(pair => pair.Key))
                    AddScreenTitles(formChildren, childTargets, trailing.Value, screenIndex);
            }

            formChildren.Add(BuildFooter(version.SubmitLabel, footerPayload, dataPrefix, isLast ? null : ScreenId(screenIndex + 1)));
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Footer, 0, null, null, screenIndex));
            screens.Add(BuildScreen(id, version.Name, formChildren, isLast));
        }

        if (screens.Count > 1) EnsureStringDataSchema(dataSchema, ContinueDataKey, WhatsAppTexts.Get("Flow.Continue", "es"));
        // T14: no se declara data vacía. Los catálogos y textos dinámicos viven en la primera pantalla.
        if (dataSchema.Count > 0)
        {
            var firstScreen = screens[0]!.AsObject();
            firstScreen.Insert(firstScreen.Count - 1, "data", dataSchema);
        }

        var root = new JsonObject
        {
            ["version"] = WhatsAppFlowLimits.FlowJsonVersion,
            ["screens"] = screens,
        };

        var flowJson = root.ToJsonString(CompactJson);
        var flowJsonUtf8 = Encoding.UTF8.GetBytes(flowJson);
        var flowJsonHash = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
        var fieldMapJson = JsonSerializer.Serialize(new WhatsAppFlowFieldMap(WhatsAppFlowLimits.Profile, fieldEntries, maxFileBytes), CompactJson);

        return new WhatsAppBuiltFlow(WhatsAppFlowLimits.Profile, flowJson, flowJsonUtf8, flowJsonHash, fieldMapJson, childTargets);
    }

    public static string BuildFlowName(string formName, int versionNumber, Guid publicationId)
    {
        ArgumentNullException.ThrowIfNull(formName);
        ArgumentOutOfRangeException.ThrowIfLessThan(versionNumber, 1);

        var hash8 = publicationId.ToString("N")[24..];
        var suffix = $" · v{VersionWireFormatter.Format(versionNumber)} · {hash8}";
        var sanitized = SanitizeFlowNamePrefix(formName);
        if (sanitized.Length == 0) sanitized = "Formulario";

        if (sanitized.Length + suffix.Length <= WhatsAppFlowLimits.FlowName)
        {
            return (sanitized + suffix).Normalize(NormalizationForm.FormC);
        }

        var maxPrefix = Math.Max(1, WhatsAppFlowLimits.FlowName - 1 - suffix.Length);
        if (maxPrefix < sanitized.Length && char.IsHighSurrogate(sanitized[maxPrefix - 1]))
        {
            maxPrefix--;
        }

        var truncated = sanitized[..maxPrefix].TrimEnd();
        return (truncated + "…" + suffix).Normalize(NormalizationForm.FormC);
    }

    public static JsonObject? BuildRuntimeData(
        StructuredFormVersion version,
        string culture,
        IReadOnlyDictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>? catalogOptions = null)
    {
        ArgumentNullException.ThrowIfNull(version);
        var lang = string.IsNullOrWhiteSpace(culture) ? "es" : culture;
        var data = new JsonObject();

        if (version.Questions.Skip(1).Any(IsFileQuestion))
            data[ContinueDataKey] = WhatsAppTexts.Get("Flow.Continue", lang);

        foreach (var question in version.Questions)
        {
            switch (question.Type)
            {
                case StructuredQuestionType.Number when string.IsNullOrWhiteSpace(question.Help):
                    {
                        var decimals = Math.Clamp(question.Decimals ?? 0, 0, 6);
                        var numKey = NumberHelpDataKey(decimals);
                        if (!data.ContainsKey(numKey))
                        {
                            data[numKey] = FormatNumberHelp(decimals, lang);
                        }
                        break;
                    }

                case StructuredQuestionType.YesNo:
                    {
                        if (!data.ContainsKey(YesNoDataKey))
                        {
                            data[YesNoDataKey] = new JsonArray(
                                new JsonObject { ["id"] = "true", ["title"] = WhatsAppTexts.Get("Flow.Yes", lang) },
                                new JsonObject { ["id"] = "false", ["title"] = WhatsAppTexts.Get("Flow.No", lang) });
                        }
                        break;
                    }

                case StructuredQuestionType.MultiChoice when string.IsNullOrWhiteSpace(question.Help):
                    {
                        var max = ResolveMaxSelections(question);
                        var multiKey = MultiChoiceHelpDataKey(max);
                        if (!data.ContainsKey(multiKey))
                        {
                            data[multiKey] = FormatChooseUpTo(max, lang);
                        }
                        break;
                    }
            }

            if (question.CatalogId is not null)
            {
                var key = FieldKey(question.FieldId);
                var offered = catalogOptions is not null && catalogOptions.TryGetValue(question.FieldId, out var list)
                    ? list
                    : [];
                var items = new JsonArray();
                foreach (var option in offered)
                {
                    var node = new JsonObject
                    {
                        ["id"] = option.Id,
                        ["title"] = option.Title,
                    };
                    if (!string.IsNullOrWhiteSpace(option.Description))
                    {
                        node["description"] = option.Description;
                    }
                    items.Add(node);
                }
                data[key] = items;
            }
        }

        // T14: sin datos dinámicos ni de sistema, no se envía objeto data vacío.
        return data.Count == 0 ? null : data;
    }

    public static IReadOnlyList<StructuredFormIssue> MapValidationPointers(
        IReadOnlyList<WhatsAppFlowChildTarget> childTargets,
        IReadOnlyList<string> pointerPaths)
    {
        ArgumentNullException.ThrowIfNull(childTargets);
        ArgumentNullException.ThrowIfNull(pointerPaths);
        if (pointerPaths.Count == 0) return [];

        var issues = new List<StructuredFormIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var targetsByScreen = childTargets.GroupBy(target => target.ScreenIndex)
            .ToDictionary(screen => screen.Key, screen => screen.ToArray());

        foreach (var pointer in pointerPaths)
        {
            if (string.IsNullOrWhiteSpace(pointer)) continue;
            var match = FormChildPointerRegex().Match(pointer);
            if (match.Success
                && TryReadPointerScreen(match, out var screenIndex)
                && targetsByScreen.TryGetValue(screenIndex, out var targets)
                && int.TryParse(match.Groups["idx"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var childIdx)
                && childIdx >= 0 && childIdx < targets.Length)
            {
                var target = targets[childIdx];
                var issue = target.Kind switch
                {
                    WhatsAppFlowChildKind.Question => new StructuredFormIssue(target.FieldId, null, null,
                        $"questions.{target.Index}", WhatsAppErrors.FlowValidationFailedCode),
                    WhatsAppFlowChildKind.Title => new StructuredFormIssue(null, target.TitleId, null,
                        $"titles.{target.Index}", WhatsAppErrors.FlowValidationFailedCode),
                    _ => new StructuredFormIssue(null, null, null, "submitLabel", WhatsAppErrors.FlowValidationFailedCode),
                };
                if (seen.Add(issue.Path)) issues.Add(issue);
            }
            else if (seen.Add("questions"))
            {
                issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowValidationFailedCode));
            }
        }

        return issues;
    }

    public static string FieldKey(Guid fieldId) => $"field_{fieldId:N}";

    private static bool TryReadPointerScreen(Match match, out int screenIndex)
    {
        var screen = match.Groups["screen"];
        screenIndex = 0;
        return !screen.Success || int.TryParse(screen.Value, NumberStyles.None, CultureInfo.InvariantCulture, out screenIndex);
    }

    private static void CheckQuestion(int index, StructuredFormQuestion question, List<StructuredFormIssue> issues)
    {
        var labelLimit = question.Type switch
        {
            StructuredQuestionType.YesNo or StructuredQuestionType.MultiChoice => WhatsAppFlowLimits.LabelExtended,
            StructuredQuestionType.Date => WhatsAppFlowLimits.LabelDate,
            StructuredQuestionType.Photo or StructuredQuestionType.Document => WhatsAppFlowLimits.LabelFile,
            _ => WhatsAppFlowLimits.LabelDefault,
        };
        if (question.Label.Length > labelLimit)
        {
            issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}.label",
                WhatsAppErrors.FlowTextTooLongCode, labelLimit, question.Label.Length));
        }

        if (question.Type == StructuredQuestionType.Choice)
        {
            if (!string.IsNullOrWhiteSpace(question.Help))
            {
                issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}.help",
                    WhatsAppErrors.FlowUnsupportedConfigurationCode));
            }
        }
        else if (question.Help is { Length: > 0 } help)
        {
            var helpLimit = question.Type is StructuredQuestionType.YesNo or StructuredQuestionType.MultiChoice || IsFileQuestion(question)
                ? WhatsAppFlowLimits.HelpExtended
                : WhatsAppFlowLimits.HelpDefault;
            if (help.Length > helpLimit)
            {
                issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}.help",
                    WhatsAppErrors.FlowTextTooLongCode, helpLimit, help.Length));
            }
        }

        if (IsFileQuestion(question) && (!StructuredAnswerRules.AreValidFileCounts(question.MinFiles, question.MaxFiles, question.Required)
            || (question.Type == StructuredQuestionType.Photo
                ? question.PhotoSource is not (StructuredPhotoSource.CameraOrGallery or StructuredPhotoSource.CameraOnly)
                : question.PhotoSource is not null)))
        {
            issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}", WhatsAppErrors.FlowUnsupportedConfigurationCode));
        }

        if (question.CatalogId is not null || question.Type is not (StructuredQuestionType.Choice or StructuredQuestionType.MultiChoice))
            return;

        var maxOptions = question.Type == StructuredQuestionType.MultiChoice
            ? WhatsAppFlowLimits.MaxMultiChoiceOptions
            : WhatsAppFlowLimits.MaxChoiceOptions;
        if (question.Options.Count > maxOptions)
        {
            issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}.options",
                WhatsAppErrors.FlowTooManyComponentsCode, maxOptions, question.Options.Count));
        }

        for (var j = 0; j < question.Options.Count; j++)
        {
            var option = question.Options[j];
            if (option.Label.Length > WhatsAppFlowLimits.OptionTitle)
            {
                issues.Add(new StructuredFormIssue(question.FieldId, null, option.ChoiceId,
                    $"questions.{index}.options.{j}.label", WhatsAppErrors.FlowTextTooLongCode,
                    WhatsAppFlowLimits.OptionTitle, option.Label.Length));
            }
        }
    }

    private static JsonObject BuildQuestionControl(StructuredFormQuestion question, string key, JsonObject dataSchema, string dataPrefix, int maxFileKiB)
    {
        var help = string.IsNullOrWhiteSpace(question.Help) ? null : question.Help;

        switch (question.Type)
        {
            case StructuredQuestionType.Photo or StructuredQuestionType.Document:
                return BuildPicker(question, key, help, maxFileKiB);

            case StructuredQuestionType.ShortText:
                {
                    var node = new JsonObject
                    {
                        ["type"] = "TextInput",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["input-type"] = "text",
                        ["required"] = question.Required,
                        ["max-chars"] = question.MaxLength ?? StructuredAnswerRules.DefaultShortTextChars,
                    };
                    if (help is not null) node["helper-text"] = help;
                    return node;
                }

            case StructuredQuestionType.LongText:
                {
                    var node = new JsonObject
                    {
                        ["type"] = "TextArea",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["required"] = question.Required,
                        ["max-length"] = question.MaxLength ?? StructuredAnswerRules.DefaultLongTextChars,
                    };
                    if (help is not null) node["helper-text"] = help;
                    return node;
                }

            case StructuredQuestionType.Number:
                {
                    var decimals = Math.Clamp(question.Decimals ?? 0, 0, 6);
                    string helperText;
                    if (help is not null)
                    {
                        helperText = help;
                    }
                    else
                    {
                        var dataKey = NumberHelpDataKey(decimals);
                        EnsureStringDataSchema(dataSchema, dataKey, FormatNumberHelp(decimals, "es"));
                        helperText = $"${{{dataPrefix}{dataKey}}}";
                    }

                    return new JsonObject
                    {
                        ["type"] = "TextInput",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["input-type"] = "text",
                        ["required"] = question.Required,
                        ["max-chars"] = WhatsAppFlowLimits.MaxNumberChars,
                        ["pattern"] = NumberPattern,
                        ["helper-text"] = helperText,
                    };
                }

            case StructuredQuestionType.Date:
                {
                    var node = new JsonObject
                    {
                        ["type"] = "CalendarPicker",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["mode"] = "single",
                        ["required"] = question.Required,
                    };
                    if (help is not null) node["helper-text"] = help;
                    return node;
                }

            case StructuredQuestionType.YesNo:
                {
                    EnsureOptionArrayDataSchema(dataSchema, YesNoDataKey, includeDescription: false,
                        new JsonArray(
                            new JsonObject { ["id"] = "true", ["title"] = "Sí" },
                            new JsonObject { ["id"] = "false", ["title"] = "No" }));

                    var node = new JsonObject
                    {
                        ["type"] = "RadioButtonsGroup",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["required"] = question.Required,
                        ["data-source"] = $"${{{dataPrefix}{YesNoDataKey}}}",
                    };
                    if (help is not null) node["description"] = help;
                    return node;
                }

            case StructuredQuestionType.Choice:
                {
                    return new JsonObject
                    {
                        ["type"] = "Dropdown",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["required"] = question.Required,
                        ["data-source"] = BuildOptionsDataSource(question, key, dataSchema, dataPrefix),
                    };
                }

            default:
                {
                    var min = Math.Max(0, question.MinSelections ?? (question.Required ? 1 : 0));
                    var max = ResolveMaxSelections(question);
                    string description;
                    if (help is not null)
                    {
                        description = help;
                    }
                    else
                    {
                        var multiKey = MultiChoiceHelpDataKey(max);
                        EnsureStringDataSchema(dataSchema, multiKey, FormatChooseUpTo(max, "es"));
                        description = $"${{{dataPrefix}{multiKey}}}";
                    }

                    var node = new JsonObject
                    {
                        ["type"] = "CheckboxGroup",
                        ["name"] = key,
                        ["label"] = question.Label,
                        ["description"] = description,
                        ["required"] = min > 0,
                        ["min-selected-items"] = min,
                        ["max-selected-items"] = max,
                        ["data-source"] = BuildOptionsDataSource(question, key, dataSchema, dataPrefix),
                    };
                    return node;
                }
        }
    }

    private static JsonNode BuildOptionsDataSource(StructuredFormQuestion question, string key, JsonObject dataSchema, string dataPrefix)
    {
        if (question.CatalogId is not null)
        {
            EnsureOptionArrayDataSchema(dataSchema, key, includeDescription: true,
                new JsonArray(new JsonObject { ["id"] = "o1", ["title"] = "Ejemplo" }));
            return $"${{{dataPrefix}{key}}}";
        }

        var items = new JsonArray();
        foreach (var option in question.Options)
        {
            items.Add(new JsonObject
            {
                ["id"] = option.ChoiceId.ToString("D"),
                ["title"] = option.Label,
            });
        }
        return items;
    }

    private static void EnsureStringDataSchema(JsonObject dataSchema, string key, string example)
    {
        if (dataSchema.ContainsKey(key)) return;
        dataSchema[key] = new JsonObject
        {
            ["type"] = "string",
            ["__example__"] = example,
        };
    }

    private static void EnsureOptionArrayDataSchema(JsonObject dataSchema, string key, bool includeDescription, JsonArray example)
    {
        if (dataSchema.ContainsKey(key)) return;
        var properties = new JsonObject
        {
            ["id"] = new JsonObject { ["type"] = "string" },
            ["title"] = new JsonObject { ["type"] = "string" },
        };
        if (includeDescription)
        {
            properties["description"] = new JsonObject { ["type"] = "string" };
        }

        dataSchema[key] = new JsonObject
        {
            ["type"] = "array",
            ["items"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
            },
            ["__example__"] = example,
        };
    }

    private static string NumberHelpDataKey(int decimals) => $"sys_num_{VersionWireFormatter.Format(decimals)}";

    private static string MultiChoiceHelpDataKey(int maxSelections) => $"sys_multi_{VersionWireFormatter.Format(maxSelections)}";

    private static string FormatChooseUpTo(int maxSelections, string language) =>
        WhatsAppTexts.Get("Flow.ChooseUpTo", language).Replace("{0}", VersionWireFormatter.Format(maxSelections), StringComparison.Ordinal);

    private static string FormatNumberHelp(int decimals, string language) => decimals switch
    {
        0 => WhatsAppTexts.Get("Flow.NumberHelp.Whole", language),
        1 => WhatsAppTexts.Get("Flow.NumberHelp.DecimalOne", language),
        _ => WhatsAppTexts.Get("Flow.NumberHelp.DecimalMany", language)
            .Replace("{0}", VersionWireFormatter.Format(decimals), StringComparison.Ordinal),
    };

    private static int ResolveMaxSelections(StructuredFormQuestion question)
    {
        if (question.CatalogId is not null)
        {
            return Math.Clamp(question.MaxSelections ?? WhatsAppFlowLimits.MaxMultiChoiceOptions, 1, WhatsAppFlowLimits.MaxMultiChoiceOptions);
        }

        var count = Math.Max(1, Math.Min(question.Options.Count, WhatsAppFlowLimits.MaxMultiChoiceOptions));
        return Math.Clamp(question.MaxSelections ?? count, 1, count);
    }

    private static long EstimateWorstCaseResponseBytes(IReadOnlyList<StructuredFormQuestion> questions)
    {
        var total = 785L;
        foreach (var question in questions)
        {
            var valueBytes = question.Type switch
            {
                StructuredQuestionType.ShortText => 2 + (6 * (question.MaxLength ?? StructuredAnswerRules.DefaultShortTextChars)),
                StructuredQuestionType.LongText => 2 + (6 * (question.MaxLength ?? StructuredAnswerRules.DefaultLongTextChars)),
                StructuredQuestionType.Number => 62,
                StructuredQuestionType.Date => 12,
                StructuredQuestionType.YesNo => 7,
                StructuredQuestionType.Choice => 38,
                StructuredQuestionType.Photo or StructuredQuestionType.Document => 2L + WhatsAppFlowLimits.BytesPerFileReference * (long)(question.MaxFiles ?? 0),
                _ => 38 * ResolveMaxSelections(question),
            };
            total += 42 + valueBytes;
        }
        return total;
    }

    private static int FindFirstTextQuestionIndex(IReadOnlyList<StructuredFormQuestion> questions)
    {
        for (var i = 0; i < questions.Count; i++)
        {
            if (questions[i].Type is StructuredQuestionType.ShortText or StructuredQuestionType.LongText) return i;
        }
        return -1;
    }

    private static string SanitizeFlowNamePrefix(string raw)
    {
        var nfc = raw.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(nfc.Length);
        var previousSpace = true;

        foreach (var ch in nfc)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!previousSpace)
                {
                    builder.Append(' ');
                    previousSpace = true;
                }
                continue;
            }

            if (char.IsLetterOrDigit(ch) || AllowedNamePunctuation.Contains(ch, StringComparison.Ordinal))
            {
                if ((ch is ']' or '}') && builder.Length > 0 && builder[^1] == ',')
                {
                    builder.Append(' ');
                }
                builder.Append(ch);
                previousSpace = false;
            }
        }

        return builder.ToString().Trim();
    }

    [GeneratedRegex(@"(?:screens(?:\[(?<screen>[^\]]+)\]|[./](?<screen>[^./]+))[./])?layout(?:\.|/)children(?:\[0\]|\.0|/0)(?:\.|/)children(?:\[(?<idx>\d+)\]|\.(?<idx>\d+)|/(?<idx>\d+))", RegexOptions.CultureInvariant)]
    private static partial Regex FormChildPointerRegex();
}
