using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public sealed class FlipOperation(bool horizontal) : ImageOperationBase
{
    public bool Horizontal { get; } = horizontal;
    public override string Name => "Отражение";

    public override void Execute(IMagickImage<ushort> image)
    {
        if (Horizontal)
            image.Flop();
        else
            image.Flip();
    }
}
