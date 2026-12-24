using ImageMagick;

namespace BatchImageProcessor.Core.Interfaces;

internal interface IImageOperation
{
    string Name { get; }
    void Execute(IMagickImage<ushort> image);
}
