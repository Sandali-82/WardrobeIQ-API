using FluentAssertions;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

// Pure logic, no dependencies to mock - each test picks measurements that
// land in exactly one branch of Classify(), with comments showing the math
// so it's clear *why* that shape was expected.
public class FaceShapeCalculatorTests
{
    [Fact]
    public void Classify_LongFace_ReturnsOblong()
    {
        // ratio = 160/100 = 1.6, which is >= 1.5 (the oblong threshold)
        var (shape, explanation) = FaceShapeCalculator.Classify(
            foreheadWidth: 90, cheekboneWidth: 100, jawlineWidth: 90, faceLength: 160);

        shape.Should().Be("oblong");
        explanation.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Classify_ShortWideFaceWithSimilarForeheadAndJaw_ReturnsRound()
    {
        // ratio = 120/100 = 1.2 (< 1.3); forehead/jaw diff = 0 (< 10% of
        // cheekbone width); cheekbones are the widest point.
        var (shape, _) = FaceShapeCalculator.Classify(
            foreheadWidth: 90, cheekboneWidth: 100, jawlineWidth: 90, faceLength: 120);

        shape.Should().Be("round");
    }

    [Fact]
    public void Classify_WideForeheadNarrowJaw_ReturnsHeart()
    {
        // forehead (110) is wider than both cheekbones (100) and jaw (80).
        // ratio = 130/100 = 1.3, which fails the round check (needs < 1.3).
        var (shape, _) = FaceShapeCalculator.Classify(
            foreheadWidth: 110, cheekboneWidth: 100, jawlineWidth: 80, faceLength: 130);

        shape.Should().Be("heart");
    }

    [Fact]
    public void Classify_SimilarForeheadCheekAndJawWithStrongJaw_ReturnsSquare()
    {
        // forehead/jaw diff = 1 (< 10% of cheekbone width); jaw (94) is
        // still >= 90% of cheekbone width (100). ratio = 135/100 = 1.35,
        // which is high enough to avoid the round branch.
        var (shape, _) = FaceShapeCalculator.Classify(
            foreheadWidth: 95, cheekboneWidth: 100, jawlineWidth: 94, faceLength: 135);

        shape.Should().Be("square");
    }

    [Fact]
    public void Classify_NarrowForeheadAndJawWithWideCheekbones_ReturnsDiamond()
    {
        // Cheekbones (100) are clearly the widest point; forehead/jaw diff
        // = 12, which is too big for round/square (need < 10% = 10) but
        // still within diamond's looser 15% (= 15) threshold.
        var (shape, _) = FaceShapeCalculator.Classify(
            foreheadWidth: 85, cheekboneWidth: 100, jawlineWidth: 97, faceLength: 120);

        shape.Should().Be("diamond");
    }

    [Fact]
    public void Classify_BalancedProportionsMatchingNoSpecificShape_ReturnsOval()
    {
        // Doesn't satisfy any specific rule: forehead/jaw diff (15) is too
        // big for round/square/diamond, forehead isn't the widest point
        // (rules out heart), and the ratio (1.25) rules out oblong.
        var (shape, _) = FaceShapeCalculator.Classify(
            foreheadWidth: 95, cheekboneWidth: 100, jawlineWidth: 80, faceLength: 125);

        shape.Should().Be("oval");
    }

    [Theory]
    [InlineData(90, 100, 90, 160)]
    [InlineData(90, 100, 90, 120)]
    [InlineData(110, 100, 80, 130)]
    public void Classify_AnyValidMeasurements_AlwaysReturnsNonEmptyExplanation(
        double forehead, double cheek, double jaw, double length)
    {
        var (_, explanation) = FaceShapeCalculator.Classify(forehead, cheek, jaw, length);

        explanation.Should().NotBeNullOrWhiteSpace();
    }
}