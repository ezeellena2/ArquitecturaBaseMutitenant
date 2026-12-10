using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormConditionEvaluatorTests
{
    private static readonly Guid RecordId = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();

    [Theory]
    [InlineData(false, false, false, false, true, true, false)]
    [InlineData(true, false, false, false, true, false, false)]
    [InlineData(true, true, true, false, true, false, true)]
    [InlineData(true, false, true, true, false, false, false)]
    public void Presence_distinguishes_missing_empty_hidden_and_answered(bool asked, bool hidden, bool hasValue,
        bool answered, bool unanswered, bool notAsked, bool notShown)
    {
        Assert.Equal(answered, FormConditionEvaluator.MatchesPresence(FormRecordConditionOperator.Answered, asked, hidden, hasValue));
        Assert.Equal(unanswered, FormConditionEvaluator.MatchesPresence(FormRecordConditionOperator.Unanswered, asked, hidden, hasValue));
        Assert.Equal(notAsked, FormConditionEvaluator.MatchesPresence(FormRecordConditionOperator.NotAsked, asked, hidden, hasValue));
        Assert.Equal(notShown, FormConditionEvaluator.MatchesPresence(FormRecordConditionOperator.NotShown, asked, hidden, hasValue));
    }

    [Fact]
    public void Visibility_honors_and_and_ignores_values_for_questions_hidden_earlier()
    {
        var firstIsYes = Condition(First, FormQuestionType.YesNo, "in", "true");
        var firstIsAnswered = Condition(First, FormQuestionType.YesNo, "answered");
        var secondIsZero = Condition(Second, FormQuestionType.Number, "equals", "0");
        var secondIsUnanswered = Condition(Second, FormQuestionType.Number, "unanswered");
        FormRecordValue[] values = [FormRecordValue.ForYesNo(RecordId, First, false), FormRecordValue.ForNumber(RecordId, Second, 0)];
        var hidden = new HashSet<Guid>();

        Assert.True(FormConditionEvaluator.IsVisible([], hidden, values));
        Assert.True(FormConditionEvaluator.IsVisible([firstIsAnswered, secondIsZero], hidden, values));
        Assert.False(FormConditionEvaluator.IsVisible([firstIsYes], hidden, values));
        hidden.Add(Second);
        Assert.False(FormConditionEvaluator.IsVisible([firstIsAnswered, secondIsZero], hidden, values));
        Assert.True(FormConditionEvaluator.IsVisible([firstIsAnswered, secondIsUnanswered], hidden, values));
    }

    [Theory]
    [InlineData(FormQuestionType.Photo)]
    [InlineData(FormQuestionType.Document)]
    public void File_presence_obeys_visibility_and_does_not_match_a_different_field(FormQuestionType type)
    {
        var answered = Condition(First, type, "answered");
        var unanswered = Condition(First, type, "unanswered");
        var file = FormRecordFile.Create(RecordId, First, 0, Guid.CreateVersion7());
        var other = FormRecordFile.Create(RecordId, Second, 0, Guid.CreateVersion7());
        var hidden = new HashSet<Guid>();

        Assert.False(FormConditionEvaluator.IsVisible([answered], hidden, [], [other]));
        Assert.True(FormConditionEvaluator.IsVisible([answered], hidden, [], [file, other]));
        hidden.Add(First);
        Assert.False(FormConditionEvaluator.IsVisible([answered], hidden, [], [file]));
        Assert.True(FormConditionEvaluator.IsVisible([unanswered], hidden, [], [file]));
    }

    private static FormRecordCondition Condition(Guid fieldId, FormQuestionType type, string @operator, params string[] values) =>
        FormRecordCondition.Create(0, fieldId, type, @operator, values).Value;
}
