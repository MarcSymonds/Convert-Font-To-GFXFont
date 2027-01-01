using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;

namespace ConvertFontToGFXFont {
	internal class Program {
		static void Main(string[] args) {
			Options? options = Options.Parse(args);

			if (options == null)
				return;

			GenerateGFXFont(options);
		}

		static void GenerateGFXFont(Options options) {
			FontStyle fontStyle = FontStyle.Regular;

			if (options.FontBold)
				fontStyle |= FontStyle.Bold;

			if (options.FontItalic)
				fontStyle |= FontStyle.Italic;

			Font font = new Font(options.FontName, options.FontSize, fontStyle, GraphicsUnit.Pixel);

			Image characterImage = new Bitmap((int)font.SizeInPoints * 2, font.Height);

			Graphics graphics = Graphics.FromImage(characterImage);

			graphics.PageUnit = GraphicsUnit.Pixel;
			graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;

			StringFormat format = StringFormat.GenericTypographic;

			float lineSpacing = font.FontFamily.GetLineSpacing(fontStyle);
			float ascent = font.FontFamily.GetCellAscent(fontStyle);
			float descent = font.FontFamily.GetCellDescent(fontStyle);
			float baseLine = font.GetHeight(graphics) * ascent / lineSpacing;

			float ascentPixel = font.Size * ascent / font.FontFamily.GetEmHeight(fontStyle);
			float descentPixel = font.Size * descent / font.FontFamily.GetEmHeight(fontStyle);

			List<GFXglyph> glyphs = new List<GFXglyph>();


			List<char> chars = new List<char>();

			int? firstPrintable = null;
			int? lastPrintable = null;

			if (options.Ranges != null && options.Ranges.Count > 0) {
				foreach (string range in options.Ranges) {
					Match match = Options.rangeParser.Match(range);

					while (match.Success) {
						int f;
						int t;

						if (match.Groups["firstAscii"].Success) {
							string m = match.Groups["firstAscii"].Value;
							f = m.ToLower().StartsWith("0x") ? Convert.ToInt32(m.Substring(2), 16) : int.Parse(m);

							m = match.Groups["lastAscii"].Value;
							t = m.ToLower().StartsWith("0x") ? Convert.ToInt32(m.Substring(2), 16) : int.Parse(m);
						}
						else {
							f = match.Groups["firstChar"].Value[0];
							t = match.Groups["lastChar"].Value[0];
						}

						if (!firstPrintable.HasValue) {
							firstPrintable = f;
							lastPrintable = t;

							for (int c = f; c <= t; c++)
								chars.Add((char)c);
						}
						else if (f < firstPrintable || f > lastPrintable || t < firstPrintable || t > lastPrintable) {
							if (f < firstPrintable && t >= firstPrintable && t <= lastPrintable)
								lastPrintable = t - 1;
							else if (t > lastPrintable && f >= firstPrintable && f <= lastPrintable)
								firstPrintable = lastPrintable + 1;

							if (f < firstPrintable && t < firstPrintable) {
								int lp = firstPrintable.Value - 1;

								while (lp > t) {
									chars.Insert(0, (char)0);
									--lp;
								}

								while (lp >= f) {
									chars.Insert(0, (char)lp);
									--lp;
								}
							}
							else {
								int lp = lastPrintable.Value + 1;

								while (lp < f) {
									chars.Add((char)0);
									lp++;
								}

								while (lp <= t) {
									chars.Add((char)lp);
									++lp;
								}
							}

							if (f < firstPrintable)
								firstPrintable = f;

							if (t > lastPrintable)
								lastPrintable = t;
						}

						match = match.NextMatch();
					}
				}

				if (options.Chars != null) {
					foreach (char ch in options.Chars) {
						int c = ch;

						if (c < firstPrintable.Value) {
							int lp = firstPrintable.Value - 1;

							while (lp > c) {
								chars.Insert(0, (char)0);
								--lp;
							}

							chars.Insert(0, ch);

							firstPrintable = c;
						}
						else if (c > lastPrintable.Value) {
							int lp = lastPrintable.Value + 1;

							while (lp < c) {
								chars.Add((char)0);
								++lp;
							}
							chars.Add(ch);

							lastPrintable = c;
						}
						else {
							int lp = c - firstPrintable.Value;

							chars[lp] = ch;
						}
					}
				}
			}
			else if (options.Chars != null) {
				firstPrintable = options.FirstCharacter;
				lastPrintable = firstPrintable + options.Chars.Length - 1;

				chars.AddRange(options.Chars);
			}

			Console.WriteLine($"const uint8_t {options.FriendlyFontName}_{options.FontSize}_Bitmaps[] PROGMEM = {{");
			Console.WriteLine("0x00, // Dummy");

			int i = 0;
			int offset = 1;

			foreach (char ch in chars) {
				int c = ch;

				if (c == 0) {
					glyphs.Add(new GFXglyph() {
						bitmapOffset = 0,
						width = 0,
						height = 0,
						xAdvance = 0,
						xOffset = 0,
						yOffset = 0,
						character = ch
					});
				}
				else {
					// Note that MeasureString, by default, adds 1/6 of an em of padding to the character to allow for certain characters to be drawn without clipping.
					// This is not desired for our purposes, so we use the overload that allows us to specify a rectangle and a StringFormat that specifies
					// GenericTypographic, which does not add this padding.
					//
					SizeF cSize = graphics.MeasureString(ch.ToString(), font, characterImage.Width, StringFormat.GenericTypographic);

					graphics.FillRectangle(Brushes.White, 0, 0, characterImage.Width, characterImage.Height);

					graphics.DrawString(ch.ToString(), font, Brushes.Black, new PointF(0, 0), format);

					int top = characterImage.Height;
					int left = characterImage.Width;
					int bottom = 0;
					int right = 0;

					for (int y = 0; y < characterImage.Height; y++) {
						for (int x = 0; x < characterImage.Width; x++) {
							Color pixelColor = ((Bitmap)characterImage).GetPixel(x, y);

							if (pixelColor.R == 0 && pixelColor.G == 0 && pixelColor.B == 0) {
								if (y < top) top = y;
								if (y > bottom) bottom = y;
								if (x < left) left = x;
								if (x > right) right = x;
							}
						}
					}

					byte b = 0;
					int bitCount = 0;
					int bytesOut = 0;

					if (top == characterImage.Height || left == characterImage.Width || bottom == 0 || right == 0) {
						left = right;
						top = bottom;

						Console.WriteLine($"0x{b:X2}, // {c}");
						bytesOut = 1;
					}
					else {
						for (int y = top; y <= bottom; y++) {
							for (int x = left; x <= right; x++) {
								Color pixelColor = ((Bitmap)characterImage).GetPixel(x, y);
								b <<= 1;

								if (pixelColor.R == 0 && pixelColor.G == 0 && pixelColor.B == 0)
									b |= 1;

								++bitCount;

								if (bitCount == 8) {
									Console.Write($"0x{b:X2}, ");
									b = 0;
									bitCount = 0;
									++bytesOut;
								}
							}
						}

						if (bitCount > 0) {
							b <<= (8 - bitCount);
							Console.Write($"0x{b:X2}, ");

							++bytesOut;
						}

						Console.WriteLine($" // {ch} / {(int)ch}");
					}

					glyphs.Add(new GFXglyph() {
						bitmapOffset = (UInt16)offset,
						width = (uint)(right - left + 1),
						height = (uint)(bottom - top + 1),
						xAdvance = (uint)cSize.Width,
						xOffset = 0,
						yOffset = -((int)ascentPixel - (top - (int)ascentPixel) - (int)descentPixel),
						character = ch
					});

					characterImage.Save($"test-{i}-{cSize.Width}x{cSize.Height}-{top}_{left}_{bottom}_{right}.jpg", ImageFormat.Jpeg);
					offset += bytesOut;
				}
			}

			Console.WriteLine($"}};");

			Console.WriteLine();

			Console.WriteLine("// uint16_t bitmapOffset, uint8_t width, uint8_t height, uint8_t xAdvance, int8_t xOffset, int8_t yOffset");
			Console.WriteLine("//");

			Console.WriteLine($"const GFXglyph {options.FriendlyFontName}_{options.FontSize}_Glyphs[] PROGMEM = {{");
			foreach (var g in glyphs)
				Console.WriteLine($"  {{ {g.bitmapOffset}, {g.width}, {g.height}, {g.xAdvance}, {g.xOffset}, {g.yOffset} }}, // {g.character}");
			Console.WriteLine($"}};");

			Console.WriteLine();
			Console.WriteLine($"const GFXfont {options.FriendlyFontName}_{options.FontSize} PROGMEM = {{");

			Console.WriteLine($"  (uint8_t*){options.FriendlyFontName}_{options.FontSize}_Bitmaps,");
			Console.WriteLine($"  (GFXglyph*){options.FriendlyFontName}_{options.FontSize}_Glyphs,");
			Console.WriteLine($"  0x{firstPrintable:X2}, 0x{lastPrintable:X2}, {font.Height}");
			Console.WriteLine("};");
		}
	}

	public class GFXglyph {
		public UInt16 bitmapOffset;
		public uint width;
		public uint height;
		public uint xAdvance;
		public int xOffset;

		public int yOffset;

		public Char character;
	}
}
