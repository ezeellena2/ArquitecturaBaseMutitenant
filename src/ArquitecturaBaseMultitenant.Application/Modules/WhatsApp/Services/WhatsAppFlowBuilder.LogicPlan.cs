using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    private const int MaxFlowRows = StructuredAnswerRules.MaxItemsPerFlow;
    private const int MaxConditionDepth = 3;

    private static bool HasFlowLogic(StructuredFormVersion form) =>
        UsesEmailProfile(form) || form.Questions.Any(question => question.VisibleIf is { Count: > 0 } || question.Type == StructuredQuestionType.Rows);

    private static bool UsesEmailProfile(StructuredFormVersion form) => form.Questions.Any(question => question.Type == StructuredQuestionType.Email);

    private static bool IsFlowInput(StructuredFormQuestion question) =>
        question.Type is not (StructuredQuestionType.Calculation or StructuredQuestionType.Rows);

    private static LogicScreenPlan PlanLogicScreens(IReadOnlyList<StructuredFormQuestion> questions)
    {
        var screens = new List<LogicScreen>();
        var blockIndex = LocateBlock(questions);
        if (blockIndex < 0)
        {
            AddFieldScreens(questions, screens, 0, questions.Count);
        }
        else
        {
            AddFieldScreens(questions, screens, 0, blockIndex);
            var block = questions[blockIndex];
            var members = Enumerable.Range(blockIndex + 1, questions.Count - blockIndex - 1)
                .TakeWhile(index => questions[index].RowsOf == block.FieldId).ToArray();
            var min = block.Rows?.MinRows ?? 0;
            var max = Math.Clamp(block.Rows?.MaxRows ?? 1, 1, MaxFlowRows);
            if (min == 0) screens.Add(new LogicScreen([], 0, AsksNext: true));
            var inputs = members.Where(index => IsFlowInput(questions[index])).ToArray();
            for (var row = 1; row <= max; row++)
                screens.Add(new LogicScreen(inputs, row, AsksNext: row >= Math.Max(min, 1) && row < max));
            AddFieldScreens(questions, screens, blockIndex + members.Length + 1, questions.Count);
        }

        if (screens.Count == 0 || screens[^1].Row is not null || IsConditionalFileScreen(questions, screens[^1]))
            screens.Add(new LogicScreen([], Closing: true));

        var owners = new Dictionary<int, int>();
        for (var screen = 0; screen < screens.Count; screen++)
        {
            if (screens[screen].Row is not null) continue;
            foreach (var index in screens[screen].Questions) owners[index] = screen;
        }

        return new LogicScreenPlan(screens, blockIndex, owners);
    }

    private static int LocateBlock(IReadOnlyList<StructuredFormQuestion> questions)
    {
        for (var index = 0; index < questions.Count; index++)
            if (questions[index].Type == StructuredQuestionType.Rows) return index;
        return -1;
    }

    private static void AddFieldScreens(IReadOnlyList<StructuredFormQuestion> questions, List<LogicScreen> screens, int start, int end)
    {
        List<int>? group = null;
        for (var index = start; index < end; index++)
        {
            var question = questions[index];
            if (!IsFlowInput(question)) continue;
            if (group is null || IsFileQuestion(question))
            {
                group = [];
                screens.Add(new LogicScreen(group));
            }

            group.Add(index);
            // La rama no debe saltear preguntas comunes. Un archivo condicional ocupa su pantalla solo.
            if (IsFileQuestion(question) && question.VisibleIf is { Count: > 0 }) group = null;
        }
    }

    private static bool IsConditionalFileScreen(IReadOnlyList<StructuredFormQuestion> questions, LogicScreen screen) =>
        screen is { Row: null, Questions.Count: 1 }
        && questions[screen.Questions[0]] is { VisibleIf.Count: > 0 } question && IsFileQuestion(question);

    private static bool CannotSkipFile(IReadOnlyList<StructuredFormQuestion> questions, LogicScreenPlan plan, int question, int depth)
    {
        if (depth != 1 || !plan.Owners.TryGetValue(question, out var screen) || screen == 0) return true;
        // Si una de estas pantallas ya decide adónde ir, no puede evaluar también el salto del selector.
        return (plan.Screens[screen - 1].Row is not null && plan.Screens.Take(screen).Any(previous => previous.AsksNext))
            || IsConditionalFileScreen(questions, plan.Screens[screen - 1])
            || IsConditionalFileScreen(questions, plan.Screens[screen + 1]);
    }

    private sealed record LogicScreen(IReadOnlyList<int> Questions, int? Row = null, bool AsksNext = false, bool Closing = false);

    private sealed record LogicScreenPlan(IReadOnlyList<LogicScreen> Screens, int BlockIndex, IReadOnlyDictionary<int, int> Owners);
}
