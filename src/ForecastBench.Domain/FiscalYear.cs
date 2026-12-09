namespace ForecastBench.Domain;

/// <summary>Une année fiscale : un libellé (ex. « FY2021 ») et ses montants par compte et par période.</summary>
public sealed class FiscalYear
{
    public FiscalYear(string label, AmountMatrix amounts)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            throw new DomainException("Une année fiscale doit avoir un libellé.");
        }

        Label = label;
        Amounts = amounts ?? throw new ArgumentNullException(nameof(amounts));
    }

    public string Label { get; }

    public AmountMatrix Amounts { get; }

    public override string ToString() => Label;
}
