using System.CommandLine;
using System.Drawing;
using System.Text.RegularExpressions;

namespace ConvertFontToGFXFont {
	public class Options {
		public static readonly Regex rangeParser = new Regex(@"((?<firstAscii>(0x[0-9a-f]{1,2}|\d{1,3}))\.\.(?<lastAscii>(0x[0-9a-f]{1,2}|\d{1,3}))|(?<firstChar>.)\.\.(?<lastChar>.))", RegexOptions.IgnoreCase);

		public string? FontName { get; set; }
		public float FontSize { get; set; }
		public bool FontBold { get; set; }
		public bool FontItalic { get; set; }


		public List<string> Ranges { get; set; }

		/*public int? FirstAscii { get; set; }
		public int? LastAscii { get; set; }

		public char? FirstChar { get; set; }
		public char? LastChar { get; set; }*/

		public string? Chars { get; set; }

		public int FirstCharacter { get; set; }



		public string FriendlyFontName {
			get {
				string name = FontName == null ? string.Empty : Regex.Replace(FontName, "[^A-Za-z0-9]+", "_");

				if (FontBold)
					name = name + "_Bold";

				if (FontItalic)
					name = name + "_Italic";

				return name;
			}
		}

		public Options() {
			FontName = "Arial";
			FontSize = 12.0f;
		}

		public static Options? Parse(string[] args) {
			Options options = new();

			RootCommand rootCommand = new();

			var fontOption = new Option<string>("--font", "-f") {
				Description = "Font name",
				DefaultValueFactory = _ => "Arial",
				Validators = {
					result => {
						if (result.Errors.Count() > 0)
							return;

						string value = result.GetValueOrDefault<string>();

						var font = new Font(value, 12.0f);

						if (!font.Name.Equals(value, StringComparison.OrdinalIgnoreCase))
							result.AddError($"Font '{value}' is not installed");
					}
				}
			};

			var fontSizeOption = new Option<float>("--font-size", "--size", "-fs") {
				Description = "Font size",
				DefaultValueFactory = _ => 12.0f,
				Validators = {
					result => {
						float value = result.GetValueOrDefault<float>();

						if (value < 1.0f)
							result.AddError("Font size must be greater than, or equal to, 1");
					}
				}
			};

			var fontStyleBoldOption = new Option<bool?>("--font-bold", "--bold", "-b") {
				Description = "Font style bold",
				Arity = ArgumentArity.Zero
			};

			var fontStyleItalicOption = new Option<bool?>("--font-italic", "--italic", "-i") {
				Description = "Font style italic",
				Arity = ArgumentArity.Zero
			};

			var rangeOption = new Option<string[]>("--range", "-r") {
				Description = "ASCII or Character range - <char>..<char> or <int>..<int>",
				//DefaultValueFactory = _ => new string[] { "32..127" },
				Arity = ArgumentArity.OneOrMore,
				AllowMultipleArgumentsPerToken = true,
				Validators = {
					result => {
						string[] ranges = result.GetValueOrDefault<string[]>();

						foreach (string range in ranges) {
							Match match = rangeParser.Match(range);

							if (!match.Success)
								result.AddError($"Invalid range {range}");
							else {
								while (match.Success && result.Errors.Count() == 0) {
									if (match.Groups["firstAscii"].Success) {
										string m = match.Groups["firstAscii"].Value;
										int f = m.ToLower().StartsWith("0x") ? Convert.ToInt32(m.Substring(2), 16) : int.Parse(m);

										m = match.Groups["lastAscii"].Value;
										int t = m.ToLower().StartsWith("0x") ? Convert.ToInt32(m.Substring(2), 16) : int.Parse(m);

										if (f < 1)
											result.AddError($"First ASCII must be greater than zero: {range}");

										if (t < 1)
											result.AddError($"Last ASCII must be greater than zero: {range}");

										if (result.Errors.Count() == 0 && t < f)
											result.AddError($"Last ASCII must be equal to or greater than From ASCII: {range}");
									}
									else if (match.Groups["firstChar"].Success) {
										char f = match.Groups["firstChar"].Value[0];
										char t = match.Groups["lastChar"].Value[0];

										if (t < f)
											result.AddError($"Last Character must be the same as or come after First Character: {range}");
									}

									match = match.NextMatch();
								}
							}
						}
					}
				}
			};

			var charsOption = new Option<string?>("--chars", "--characters", "-c") {
				Description = "Include only these Characters"
			};

			var firstCharacterOption = new Option<int>("--first-character", "-fc") {
				Description = "ASCII code to print the first character within the Characters set",
				Arity = ArgumentArity.ZeroOrOne,
				DefaultValueFactory = _ => 0x41,
				Validators = {
					result => {

					}
				}
			};

			rootCommand.Options.Add(fontOption);
			rootCommand.Options.Add(fontSizeOption);
			rootCommand.Options.Add(fontStyleBoldOption);
			rootCommand.Options.Add(fontStyleItalicOption);
			rootCommand.Options.Add(rangeOption);
			rootCommand.Options.Add(charsOption);
			rootCommand.Options.Add(firstCharacterOption);

			rootCommand.SetAction(parseResult => {
				options.FontName = parseResult.GetValue<string>(fontOption);
				options.FontSize = parseResult.GetValue<float>(fontSizeOption);

				options.FontBold = parseResult.GetValue<bool?>(fontStyleBoldOption) != null;
				options.FontItalic = parseResult.GetValue<bool?>(fontStyleItalicOption) != null;

				options.Chars = parseResult.GetValue<string?>(charsOption);
				options.FirstCharacter = parseResult.GetValue<int>(firstCharacterOption);

				options.Ranges = [.. parseResult.GetValue<string[]>(rangeOption)];
			});

			ParseResult argsResult = rootCommand.Parse(args);

			if (argsResult.Invoke() != 0)
				return null;

			return options;
		}
	}
}
