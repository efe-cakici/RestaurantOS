using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using RestaurantOS.Services;

namespace RestaurantOS.Controls;

public partial class TableStatusIndicator : UserControl
{
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(
            nameof(Status),
            typeof(TableDetailState),
            typeof(TableStatusIndicator),
            new PropertyMetadata(
                TableDetailState.Available,
                OnStatusChanged));

    public TableDetailState Status
    {
        get => (TableDetailState)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public TableStatusIndicator()
    {
        InitializeComponent();

        ApplyStatus(Status);
    }

    private static void OnStatusChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e)
    {
        if (d is TableStatusIndicator indicator)
        {
            indicator.ApplyStatus((TableDetailState)e.NewValue);
        }
    }

    private void ApplyStatus(TableDetailState status)
    {
        switch (status)
        {
            case TableDetailState.Available:

                ApplyAppearance(
                    text: "Available",
                    borderColor: "#8ACB96",
                    backgroundTop: "#F225482D",
                    backgroundBottom: "#F217291C",
                    glowColor: "#82D994",
                    iconColor: "#9CDEA5",
                    textColor: "#C1E9C6",
                    iconData: "M2,6 L5,9 L11,3",
                    iconSize: 10,
                    iconThickness: 1.5);

                break;

            case TableDetailState.Preparing:

                ApplyAppearance(
                    text: "Preparing",
                    borderColor: "#E6B45F",
                    backgroundTop: "#F2503617",
                    backgroundBottom: "#F22F210F",
                    glowColor: "#F4B84F",
                    iconColor: "#FFD28A",
                    textColor: "#FFE0A3",
                    iconData: "M1,11 H15 " +
                              "M3,9 C3,5 5,3 8,3 " +
                              "C11,3 13,5 13,9 Z " +
                              "M8,1 V3",
                    iconSize: 11,
                    iconThickness: 1.5);

                break;

            case TableDetailState.Occupied:

                ApplyAppearance(
                    text: "Occupied",
                    borderColor: "#D87970",
                    backgroundTop: "#F2502925",
                    backgroundBottom: "#F22F1918",
                    glowColor: "#EF8C80",
                    iconColor: "#FFB3A9",
                    textColor: "#FFD0CA",
                    iconData: "M5,1 " +
                              "A2.5,2.5 0 1 1 5,6 " +
                              "A2.5,2.5 0 1 1 5,1 " +
                              "M12,1 " +
                              "A2.5,2.5 0 1 1 12,6 " +
                              "A2.5,2.5 0 1 1 12,1 " +
                              "M1,13 V11 Q1,8 5,8 " +
                              "Q9,8 9,11 V13 " +
                              "M11,8 Q16,8 16,11 V13",
                    iconSize: 11,
                    iconThickness: 1.5);

                break;

            case TableDetailState.Cleaning:

                ApplyAppearance(
                    text: "Cleaning",
                    borderColor: "#77ACDD",
                    backgroundTop: "#F2233A50",
                    backgroundBottom: "#F2152331",
                    glowColor: "#8EC5F5",
                    iconColor: "#AFD8FF",
                    textColor: "#CEE6FF",
                    iconData: "M5,0 L6.5,4 L10,5.5 " +
                              "L6.5,7 L5,11 L3.5,7 " +
                              "L0,5.5 L3.5,4 Z " +
                              "M12,0 V4 M10,2 H14 " +
                              "M12,8 V12 M10,10 H14",
                    iconSize: 11,
                    iconThickness: 1.3);

                break;
        }
    }

    private void ApplyAppearance(
        string text,
        string borderColor,
        string backgroundTop,
        string backgroundBottom,
        string glowColor,
        string iconColor,
        string textColor,
        string iconData,
        double iconSize,
        double iconThickness)
    {
        StatusBody.Stroke =
            new SolidColorBrush(ParseColor(borderColor));

        StatusBody.Fill = new LinearGradientBrush(
            ParseColor(backgroundTop),
            ParseColor(backgroundBottom),
            new Point(0, 0),
            new Point(0, 1));

        StatusBody.Effect = new DropShadowEffect
        {
            Color = ParseColor(glowColor),
            BlurRadius = 11,
            ShadowDepth = 0,
            Opacity = 0.80
        };

        StatusIcon.Data = Geometry.Parse(iconData);

        StatusIcon.Stroke =
            new SolidColorBrush(ParseColor(iconColor));

        StatusIcon.Width = iconSize;
        StatusIcon.Height = iconSize;
        StatusIcon.StrokeThickness = iconThickness;

        StatusText.Text = text;

        StatusText.Foreground =
            new SolidColorBrush(ParseColor(textColor));
    }

    private static Color ParseColor(string value)
    {
        return (Color)ColorConverter.ConvertFromString(value);
    }
}