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
/// Arma el perfil <c>flow-static-7.3-r9</c>, comprueba límites en UTF-16 y presupuesto de respuesta de 16 KiB, normaliza el nombre único
/// del Flow en NFC (165), construye el <c>data</c> dinámico en el idioma del destinatario sin mapa vacío (T6 y T14) y mapea punteros de
/// error de Meta a preguntas sin exponer texto crudo de Meta (E14, §14 y B6).
/// </summary>
internal static partial class WhatsAppFlowBuilder
{
    public const string NumberPattern = "^-?(0|[1-9][0-9]*)([,.][0-9]+)?$";
    private const string YesNoDataKey = "sys_yes_no";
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

        var componentCount = 1 + version.Questions.Count + version.Titles.Count;
        if (componentCount > WhatsAppFlowLimits.MaxScreenComponents)
        {
            issues.Add(new StructuredFormIssue(null, null, null, "questions", WhatsAppErrors.FlowTooManyComponentsCode,
                WhatsAppFlowLimits.MaxScreenComponents, componentCount));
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

        if (EstimateWorstCaseResponseBytes(version.Questions) > WhatsAppFlowLimits.MaxResponseBytes)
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

        var dataSchema = new JsonObject();
        var formChildren = new JsonArray();
        var footerPayload = new JsonObject();
        var childTargets = new List<WhatsAppFlowChildTarget>(version.Questions.Count + version.Titles.Count + 1);
        var fieldEntries = new List<WhatsAppFlowFieldEntry>(version.Questions.Count);

        var titlesByStart = version.Titles
            .Select((title, index) => (Title: title, Index: index))
            .GroupBy(entry => entry.Title.Start)
            .ToDictionary(group => group.Key, group => group.ToArray());

        for (var qIndex = 0; qIndex < version.Questions.Count; qIndex++)
        {
            if (titlesByStart.TryGetValue(qIndex, out var precedingTitles))
            {
                foreach (var (title, tIndex) in precedingTitles)
                {
                    formChildren.Add(new JsonObject
                    {
                        ["type"] = "TextSubheading",
                        ["text"] = title.Text,
                    });
                    childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Title, tIndex, null, title.TitleId));
                }
            }

            var question = version.Questions[qIndex];
            var key = FieldKey(question.FieldId);
            formChildren.Add(BuildQuestionControl(question, key, dataSchema));
            childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Question, qIndex, question.FieldId, null));
            footerPayload[key] = $"${{form.{key}}}";

            var staticOptions = question.CatalogId is null && question.Options.Count > 0
                ? question.Options.ToDictionary(opt => opt.ChoiceId.ToString("D"), opt => opt.Label, StringComparer.Ordinal)
                : null;
            fieldEntries.Add(new WhatsAppFlowFieldEntry(
                key,
                question.FieldId,
                question.Type,
                question.Required,
                question.MaxLength,
                question.Decimals,
                question.MinSelections,
                question.MaxSelections,
                question.CatalogId,
                staticOptions,
                HasCustomHelp: !string.IsNullOrWhiteSpace(question.Help),
                Label: question.Label));
        }

        // Títulos ubicados al final (si llegara una versión tolerante).
        foreach (var (start, trailingTitles) in titlesByStart.Where(pair => pair.Key >= version.Questions.Count).OrderBy(pair => pair.Key))
        {
            _ = start;
            foreach (var (title, tIndex) in trailingTitles)
            {
                formChildren.Add(new JsonObject
                {
                    ["type"] = "TextSubheading",
                    ["text"] = title.Text,
                });
                childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Title, tIndex, null, title.TitleId));
            }
        }

        formChildren.Add(new JsonObject
        {
            ["type"] = "Footer",
            ["label"] = version.SubmitLabel,
            ["on-click-action"] = new JsonObject
            {
                ["name"] = "complete",
                ["payload"] = footerPayload,
            },
        });
        childTargets.Add(new WhatsAppFlowChildTarget(WhatsAppFlowChildKind.Footer, 0, null, null));

        var screen = new JsonObject
        {
            ["id"] = WhatsAppFlowLimits.ScreenId,
            ["title"] = version.Name,
            ["terminal"] = true,
        };
        // T14: un Flow o mensaje sin datos no lleva propiedad data vacía.
        if (dataSchema.Count > 0)
        {
            screen["data"] = dataSchema;
        }

        screen["layout"] = new JsonObject
        {
            ["type"] = "SingleColumnLayout",
            ["children"] = new JsonArray(new JsonObject
            {
                ["type"] = "Form",
                ["name"] = "form",
                ["children"] = formChildren,
            }),
        };

        var root = new JsonObject
        {
            ["version"] = WhatsAppFlowLimits.FlowJsonVersion,
            ["screens"] = new JsonArray(screen),
        };

        var flowJson = root.ToJsonString(CompactJson);
        var flowJsonUtf8 = Encoding.UTF8.GetBytes(flowJson);
        var flowJsonHash = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
        var fieldMapJson = JsonSerializer.Serialize(new WhatsAppFlowFieldMap(WhatsAppFlowLimits.Profile, fieldEntries), CompactJson);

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

        foreach (var pointer in pointerPaths)
        {
            if (string.IsNullOrWhiteSpace(pointer)) continue;
            var match = FormChildPointerRegex().Match(pointer);
            if (match.Success
                && int.TryParse(match.Groups["idx"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var childIdx)
                && childIdx >= 0
                && childIdx < childTargets.Count)
            {
                var target = childTargets[childIdx];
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

    private static void CheckQuestion(int index, StructuredFormQuestion question, List<StructuredFormIssue> issues)
    {
        // Quitar en E18 B3, cuando este perfil construya PhotoPicker y DocumentPicker.
        if (question.Type is StructuredQuestionType.Photo or StructuredQuestionType.Document)
        {
            issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}", WhatsAppErrors.FlowAccountUnavailableCode));
            return;
        }
        var labelLimit = question.Type switch
        {
            StructuredQuestionType.YesNo or StructuredQuestionType.MultiChoice => WhatsAppFlowLimits.LabelExtended,
            StructuredQuestionType.Date => WhatsAppFlowLimits.LabelDate,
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
            var helpLimit = question.Type is StructuredQuestionType.YesNo or StructuredQuestionType.MultiChoice
                ? WhatsAppFlowLimits.HelpExtended
                : WhatsAppFlowLimits.HelpDefault;
            if (help.Length > helpLimit)
            {
                issues.Add(new StructuredFormIssue(question.FieldId, null, null, $"questions.{index}.help",
                    WhatsAppErrors.FlowTextTooLongCode, helpLimit, help.Length));
            }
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

    private static JsonObject BuildQuestionControl(StructuredFormQuestion question, string key, JsonObject dataSchema)
    {
        var help = string.IsNullOrWhiteSpace(question.Help) ? null : question.Help;

        switch (question.Type)
        {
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
                        helperText = $"${{data.{dataKey}}}";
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
                        ["data-source"] = $"${{data.{YesNoDataKey}}}",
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
                        ["data-source"] = BuildOptionsDataSource(question, key, dataSchema),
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
                        description = $"${{data.{multiKey}}}";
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
                        ["data-source"] = BuildOptionsDataSource(question, key, dataSchema),
                    };
                    return node;
                }
        }
    }

    private static JsonNode BuildOptionsDataSource(StructuredFormQuestion question, string key, JsonObject dataSchema)
    {
        if (question.CatalogId is not null)
        {
            EnsureOptionArrayDataSchema(dataSchema, key, includeDescription: true,
                new JsonArray(new JsonObject { ["id"] = "o1", ["title"] = "Ejemplo" }));
            return $"${{data.{key}}}";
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

    private static int EstimateWorstCaseResponseBytes(IReadOnlyList<StructuredFormQuestion> questions)
    {
        var total = 785;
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

    [GeneratedRegex(@"layout(?:\.|/)children(?:\[0\]|\.0|/0)(?:\.|/)children(?:\[(?<idx>\d+)\]|\.(?<idx>\d+)|/(?<idx>\d+))", RegexOptions.CultureInvariant)]
    private static partial Regex FormChildPointerRegex();
}
