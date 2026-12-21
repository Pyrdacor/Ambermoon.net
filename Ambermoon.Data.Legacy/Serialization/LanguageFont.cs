using System.Collections.Generic;
using System.Text;

namespace Ambermoon.Data.Legacy.Serialization;

/// <summary>
/// The intro and outro font of a translation (remake-only file "Fonts.amb").
///
/// The file is the output of the AmbermoonFontCreator, which is also used by the
/// release creator for the translated intro and extro. It is created from the
/// font.json, SmallGlyphs.png and LargeGlyphs.png of the translation.
/// </summary>
internal static class LanguageFont
{
	public const string FileName = "Fonts.amb";

	/// <summary>
	/// Replaces the given glyphs by the glyphs of the translation font if the game data provides one.
	/// </summary>
	public static bool TryLoad(ILegacyGameData gameData, Dictionary<char, Glyph> glyphs, Dictionary<char, Glyph> largeGlyphs)
	{
		if (!gameData.Files.TryGetValue(FileName, out var container))
			return false;

		var reader = container.Files[1];
		reader.Position = 0;
		int numChars = reader.ReadByte();
		int numGlyphs = reader.ReadByte();
		int glyphHeight = reader.ReadByte();
		int largeGlyphHeight = reader.ReadByte();
		reader.Position += 6; // used glyph heights, line heights and space advances

		var glyphMapping = reader.ReadBytes(numChars);
		reader.Position += numChars % 2;
		var advances = reader.ReadBytes(numGlyphs);
		reader.Position += numGlyphs % 2;
		var largeAdvances = reader.ReadBytes(numGlyphs);
		reader.Position += numGlyphs % 2;
		var glyphData = reader.ReadBytes(numGlyphs * glyphHeight * 2);
		var largeGlyphData = reader.ReadBytes(numGlyphs * largeGlyphHeight * 4);

		// the glyph mapping is indexed by the character code of the 1-byte encoding the translation uses
		var encoding = GetEncoding(gameData.Language);
		var characters = new char[numChars];

		for (int i = 0; i < numChars; ++i)
			characters[i] = encoding.GetString([(byte)(0x20 + i)])[0];

		void LoadFont(Dictionary<char, Glyph> font, byte[] glyphAdvances, byte[] data, int width, int height)
		{
			int bytesPerRow = width / 8;
			int bytesPerGlyph = bytesPerRow * height;
			// glyphs of the original font are only kept for characters the translation font has no glyph for
			var loadedCharacters = new HashSet<char>();

			for (int i = 1; i < numChars; ++i)
			{
				int index = glyphMapping[i];

				if (index >= numGlyphs || !loadedCharacters.Add(characters[i]))
					continue;

				var graphic = new Graphic
				{
					Width = width,
					Height = height,
					IndexedGraphic = true,
					Data = new byte[width * height]
				};
				int offset = index * bytesPerGlyph;

				for (int y = 0; y < height; ++y)
				{
					for (int x = 0; x < width; ++x)
					{
						if ((data[offset + x / 8] & (0x80 >> (x % 8))) != 0)
							graphic.Data[x + y * width] = (byte)Enumerations.Color.White;
					}

					offset += bytesPerRow;
				}

				font[characters[i]] = new Glyph
				{
					Advance = glyphAdvances[index],
					Graphic = graphic
				};
			}
		}

		LoadFont(glyphs, advances, glyphData, 16, glyphHeight);
		LoadFont(largeGlyphs, largeAdvances, largeGlyphData, 32, largeGlyphHeight);

		return true;
	}

	// the encodings of Translations/<Language>/encoding.txt in the Ambermoon repository
	static Encoding GetEncoding(GameLanguage language)
	{
		if (language == GameLanguage.Czech || language == GameLanguage.Polish)
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			return Encoding.GetEncoding(852);
		}

		return Encoding.Latin1;
	}
}
