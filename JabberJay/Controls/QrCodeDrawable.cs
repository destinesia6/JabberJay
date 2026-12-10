using Microsoft.Maui.Graphics;

namespace JabberJay.Controls;

public sealed class QrCodeDrawable : IDrawable
{
  public bool[,]? Matrix { get; set; }

  public void Draw(ICanvas canvas, RectF dirtyRect)
  {
    canvas.SaveState();

    canvas.FillColor = Colors.White;
    canvas.FillRectangle(dirtyRect);

    bool[,]? matrix = Matrix;
    if (matrix == null)
    {
      canvas.RestoreState();
      return;
    }

    int count = matrix.GetLength(0);
    if (count <= 0)
    {
      canvas.RestoreState();
      return;
    }

    const int quietModules = 4;
    int totalModules = count + quietModules * 2;
    float side = Math.Min(dirtyRect.Width, dirtyRect.Height);
    float moduleSize = side / totalModules;
    float originX = dirtyRect.Left + (dirtyRect.Width - moduleSize * totalModules) / 2f;
    float originY = dirtyRect.Top + (dirtyRect.Height - moduleSize * totalModules) / 2f;

    canvas.FillColor = Color.FromArgb("#0F172A");

    for (int r = 0; r < count; r++)
    {
      float y = originY + (r + quietModules) * moduleSize;
      for (int c = 0; c < count; c++)
      {
        if (!matrix[r, c])
        {
          continue;
        }

        float x = originX + (c + quietModules) * moduleSize;
        canvas.FillRectangle(x, y, moduleSize + 0.35f, moduleSize + 0.35f);
      }
    }

    canvas.RestoreState();
  }
}
