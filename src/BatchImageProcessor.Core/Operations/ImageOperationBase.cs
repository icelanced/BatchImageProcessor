using BatchImageProcessor.Core.Interfaces;
using ImageMagick;

namespace BatchImageProcessor.Core.Operations;

public abstract class ImageOperationBase : IImageOperation
{
    public abstract string Name { get; }
    public abstract void Execute(IMagickImage<ushort> image);
}
