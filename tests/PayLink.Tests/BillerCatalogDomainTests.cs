using PayLink.Domain.Billers;

namespace PayLink.Tests;

public sealed class BillerCatalogDomainTests
{
    [Fact]
    public void Biller_NormalizesCodeAndTrimsName()
    {
        var biller = new Biller(" electro-co ", " ElectroCo ", " Electricity provider ");

        Assert.Equal("ELECTRO-CO", biller.Code);
        Assert.Equal("ElectroCo", biller.Name);
        Assert.Equal("Electricity provider", biller.Description);
        Assert.True(biller.IsActive);
    }

    [Fact]
    public void Biller_RejectsCodeWithSpacesOrSpecialCharacters()
    {
        Assert.Throws<ArgumentException>(() => new Biller("ELECTRO CO", "ElectroCo"));
        Assert.Throws<ArgumentException>(() => new Biller("ELECTRO/CO", "ElectroCo"));
    }

    [Fact]
    public void Biller_CanBeDisabledAndReEnabled()
    {
        var biller = new Biller("AQUA-CO", "AquaCo");

        biller.SetActive(false);
        Assert.False(biller.IsActive);

        biller.SetActive(true);
        Assert.True(biller.IsActive);
    }

    [Fact]
    public void Service_RejectsAmountOutsideProjectSinglePaymentRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BillerServiceItem(
            1, "ELECTRICITY", "Electricity", 1m, 100m, InquiryMode.Live));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BillerServiceItem(
            1, "ELECTRICITY", "Electricity", 5m, 10001m, InquiryMode.Live));
    }

    [Fact]
    public void Service_RejectsMinimumGreaterThanMaximum()
    {
        Assert.Throws<ArgumentException>(() => new BillerServiceItem(
            1, "ELECTRICITY", "Electricity", 100m, 50m, InquiryMode.Live));
    }

    [Fact]
    public void Service_RejectsAmountsWithMoreThanTwoDecimalPlaces()
    {
        Assert.Throws<ArgumentException>(() => new BillerServiceItem(
            1, "ELECTRICITY", "Electricity", 5.001m, 100m, InquiryMode.Live));
    }

    [Fact]
    public void ServiceInputField_RejectsInvalidLengthRange()
    {
        Assert.Throws<ArgumentException>(() => new ServiceInputField(
            1, "meter_number", "Meter Number", InputFieldType.Text,
            true, 0, minLength: 12, maxLength: 6));
    }

    [Fact]
    public void ServiceInputField_NormalizesNameAndKeepsDisplayMetadata()
    {
        var field = new ServiceInputField(
            1, " Meter_Number ", "Meter Number", InputFieldType.Text,
            true, 1, minLength: 6, maxLength: 20);

        Assert.Equal("meter_number", field.Name);
        Assert.Equal("Meter Number", field.Label);
        Assert.True(field.IsRequired);
        Assert.Equal(1, field.DisplayOrder);
    }
}
