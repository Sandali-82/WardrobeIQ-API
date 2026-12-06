using FluentAssertions;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

// Same style as FaceShapeCalculatorTests - each case is picked to land in
// exactly one branch, with the math spelled out in comments.
public class BodyShapeCalculatorTests
{
    [Fact]
    public void Classify_BalancedBustAndHipsWithDefinedWaist_ReturnsHourglass()
    {
        // bustHipDiff = |100-95| = 5, within bust*0.15 = 15.
        // waistDefinition = min(100,95) - 80 = 15, exactly meeting bust*0.15 = 15.
        var (shape, explanation) = BodyShapeCalculator.Classify(
            shoulderWidth: 95, bustWidth: 100, waistWidth: 80, hipWidth: 95);

        shape.Should().Be("hourglass");
        explanation.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Classify_HipsWiderThanBustAndShoulders_ReturnsPear()
    {
        // hip (120) > bust*1.1 (110) and > shoulder*1.1 (99).
        // bustHipDiff = |100-120| = 20, which is over bust*0.15 = 15, so
        // this doesn't accidentally qualify as hourglass first.
        var (shape, _) = BodyShapeCalculator.Classify(
            shoulderWidth: 90, bustWidth: 100, waistWidth: 80, hipWidth: 120);

        shape.Should().Be("pear");
    }

    [Fact]
    public void Classify_ShouldersWiderThanHips_ReturnsInvertedTriangle()
    {
        // shoulder (120) > hip*1.1 (99). waistDefinition = min(100,90) - 85
        // = 5, below bust*0.15 = 15, so this isn't mistaken for hourglass.
        var (shape, _) = BodyShapeCalculator.Classify(
            shoulderWidth: 120, bustWidth: 100, waistWidth: 85, hipWidth: 90);

        shape.Should().Be("inverted triangle");
    }

    [Fact]
    public void Classify_LittleWaistDefinitionWithFullerMidsection_ReturnsApple()
    {
        // waistDefinition = min(100,95) - 95 = 0, under bust*0.05 = 5.
        var (shape, _) = BodyShapeCalculator.Classify(
            shoulderWidth: 95, bustWidth: 100, waistWidth: 95, hipWidth: 95);

        shape.Should().Be("apple");
    }

    [Fact]
    public void Classify_SimilarBustWaistAndHipsWithModerateDefinition_ReturnsRectangle()
    {
        // waistDefinition = min(100,95) - 90 = 5 - too small for hourglass
        // (needs >= 15) but not small enough for apple (needs < 5), and no
        // measurement is disproportionate enough for pear/inverted triangle.
        var (shape, _) = BodyShapeCalculator.Classify(
            shoulderWidth: 95, bustWidth: 100, waistWidth: 90, hipWidth: 95);

        shape.Should().Be("rectangle");
    }

    [Theory]
    [InlineData(95, 100, 80, 95)]
    [InlineData(90, 100, 80, 120)]
    [InlineData(120, 100, 85, 90)]
    public void Classify_AnyValidMeasurements_AlwaysReturnsNonEmptyExplanation(
        double shoulder, double bust, double waist, double hip)
    {
        var (_, explanation) = BodyShapeCalculator.Classify(shoulder, bust, waist, hip);

        explanation.Should().NotBeNullOrWhiteSpace();
    }
}