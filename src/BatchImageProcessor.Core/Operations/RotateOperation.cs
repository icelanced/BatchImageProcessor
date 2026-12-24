using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public sealed class RotateOperation : ImageOperationBase
{
    public RotateOperation(double degrees)
    {
        if (!double.IsFinite(degrees))
            throw new ArgumentOutOfRangeException(nameof(degrees));
        Degrees = degrees;
    }

    public double Degrees { get; }
    public override string Name => "Вращение";

    public override void Execute(IMagickImage<ushort> image)
    {
        image.Rotate(Degrees);
        image.ResetPage();
    }
}
