using Microsoft.UI.Xaml.Controls;
using Windows.Globalization.NumberFormatting;

namespace HardwareHub.App.Controls;

/// <summary>Ô nhập tiền: số nguyên đồng, có dấu phân cách hàng nghìn.</summary>
public sealed partial class MoneyBox : NumberBox
{
    public MoneyBox()
    {
        NumberFormatter = new DecimalFormatter
        {
            IntegerDigits = 1,
            FractionDigits = 0,
            IsGrouped = true,
            NumberRounder = new IncrementNumberRounder { Increment = 1, RoundingAlgorithm = RoundingAlgorithm.RoundHalfUp },
        };
        Minimum = 0;
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden;
        ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten;
    }
}

/// <summary>Ô nhập số lượng: tối đa 3 chữ số thập phân.</summary>
public sealed partial class QuantityBox : NumberBox
{
    public QuantityBox()
    {
        NumberFormatter = new DecimalFormatter
        {
            IntegerDigits = 1,
            FractionDigits = 0,
            IsGrouped = true,
            NumberRounder = new IncrementNumberRounder { Increment = 0.001, RoundingAlgorithm = RoundingAlgorithm.RoundHalfUp },
        };
        Minimum = 0;
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact;
        SmallChange = 1;
        ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten;
    }
}
