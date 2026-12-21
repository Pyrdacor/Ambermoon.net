/*
 * CustomOutro.cs - Remake outro sequence
 *
 * Copyright (C) 2021-2025  Robert Schneckenhaus <robert.schneckenhaus@web.de>
 *
 * This file is part of Ambermoon.net.
 *
 * Ambermoon.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * Ambermoon.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with Ambermoon.net. If not, see <http://www.gnu.org/licenses/>.
 */

using Ambermoon.Data;
using Ambermoon.Data.Enumerations;
using Ambermoon.Render;
using Ambermoon.UI;
using System.Collections.Immutable;
using TextColor = Ambermoon.Data.Enumerations.Color;

namespace Ambermoon.Game
{
    internal class CustomOutro
    {
        Credits? credits;
        readonly Game game;
        readonly Layout layout;
        readonly IGameRenderView renderView;
        readonly Savegame savegame;
        readonly List<Popup> popups = [];
        readonly List<ISprite> images = [];
        readonly List<UIText> texts = [];
        readonly List<IColoredRect> areas = [];
        readonly List<Panel> panels = [];
        ISprite? eagle = null;
        const uint EgilPortraiIndex = 5;
        const uint PyrdacorPortraitIndex = 95;

        public bool CreditsActive => credits != null;

        public CustomOutro(Game game, Layout layout, Savegame savegame)
        {
            this.game = game;
            this.layout = layout;
            renderView = layout.RenderView;
            this.savegame = savegame;

            game.EnableTimeEvents(false);

            var hero = savegame.PartyMembers[1];
            string ProcessText(string text) => text.Replace("~HERO~", hero.Name);

            void AddConversationText(TimeSpan delay, Rect rect, int textIndex, TextColor textColor = TextColor.Bright)
            {
                AddAction(delay, new ShowConversationTextAction(rect,
                    ProcessText(LanguageDependentStrings[game.GameLanguage][textIndex]), 50, textColor));
            }

            Position conversationImagePosition = new(31, 64);
            Rect conversationArea = new(62, 61, 120, 56);

            AddAction(TimeSpan.Zero, new ShowConversationPortraitAction(EgilPortraiIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 0);
            AddConversationText(TimeSpan.FromMilliseconds(1250), conversationArea, 1);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromMilliseconds(250), new ShowConversationPortraitAction(hero.PortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 2);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.Zero, new CustomAction(finished => game.RemovePartyMember(1, false, finished)));
            AddAction(TimeSpan.FromSeconds(3), new CustomAction(finished =>
            {
                int numMoves = 7;

                void MoveShipLeft()
                {
                    --game.CurrentSavegame!.TransportLocations[0].Position.X;
                    game.UpdateTransportPosition(0);

                    if (--numMoves == 0)
                        finished?.Invoke();
                    else
                        game.AddTimedEvent(TimeSpan.FromMilliseconds(300), MoveShipLeft);
                }

                MoveShipLeft();
            }));
            AddAction(TimeSpan.FromMilliseconds(2500), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(500), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(500), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(500), new CustomAction(finished =>
            {
                game.EnableMusicChange(false);
                game.ToggleTransport();
                game.EnableMusicChange(true);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(500), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(250), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(250), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(250), new CustomAction(finished =>
            {
                game.Move(false, 0.0f, CursorType.ArrowRight);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromSeconds(2), new ShowConversationPortraitAction(hero.PortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 3);
            AddAction(TimeSpan.FromMilliseconds(2500), new ClearAction());
            AddAction(TimeSpan.FromMilliseconds(800), new CustomAction(finished =>
            {
                int numMoves = 10;
                int xPerMove = -8;
                int yPerMove = 6;
                int numDownMoves = 8;

                var travelInfoEagle = renderView.GameData.GetTravelGraphicInfo(TravelType.Eagle, CharacterDirection.Left);
                eagle = layout.AddMapCharacterSprite(new Rect(new Position(198, 58), new Size((int)travelInfoEagle.Width, (int)travelInfoEagle.Height)),
                    Graphics.TravelGraphicOffset + (uint)TravelType.Eagle * 4 + 3, ushort.MaxValue);
                eagle.ClipArea = Game.Map2DViewArea;

                void MoveEagleDownLeft()
                {
                    eagle.X += xPerMove;
                    if (numDownMoves-- > 0)
                        eagle.Y += yPerMove;

                    if (--numMoves == 0)
                    {
                        game.PlayMusic(Song.TheUhOhSong);
                        game.AddTimedEvent((game.GetCurrentSongDuration() ?? TimeSpan.FromSeconds(11)) * 2 - TimeSpan.FromMilliseconds(10),
                            () => game.PlayMusic(Song.Ship));
                        finished?.Invoke();
                    }
                    else
                        game.AddTimedEvent(TimeSpan.FromMilliseconds(100), MoveEagleDownLeft);
                }

                MoveEagleDownLeft();
            }));
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(PyrdacorPortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 4);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(hero.PortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 5);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(PyrdacorPortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 6);
            AddConversationText(TimeSpan.FromMilliseconds(1250), conversationArea, 7);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(hero.PortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 8);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(PyrdacorPortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 9);
            AddAction(TimeSpan.FromSeconds(2), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(hero.PortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 10);
            AddAction(TimeSpan.FromMilliseconds(1250), new ClearAction());
            AddAction(TimeSpan.FromSeconds(1), new ShowConversationPortraitAction(PyrdacorPortraitIndex, conversationImagePosition));
            AddConversationText(TimeSpan.FromMilliseconds(250), conversationArea, 11);
            float volume = game.AudioOutput.Volume;
            AddAction(TimeSpan.FromMilliseconds(3500), new CustomAction(finished =>
            {
                float factor = 0.99f;
                void ReduceVolume()
                {
                    game.AudioOutput.Volume *= factor;
                    factor -= 0.02f;
                };
                ReduceVolume();
                for (int i = 0; i < 10; ++i)
                    game.AddTimedEvent(TimeSpan.FromMilliseconds(100 + i * 100), ReduceVolume);
                finished?.Invoke();
            }));
            AddAction(TimeSpan.FromMilliseconds(1050), new CustomAction(finished =>
            {
                game.Pause();
                game.StartSequence();
                layout.AddFadeEffect(new Rect(0, 0, Global.VirtualScreenWidth, Global.VirtualScreenHeight), Render.Color.Black, FadeEffectType.FadeIn, GameCore.FadeTime);
                game.AddTimedEvent(TimeSpan.FromMilliseconds(Game.FadeTime), () =>
                {
                    Clear();
                    game.EnableTimeEvents(true);
                    game.PrepareOutro();
                    game.PlayMusic(Song.VoiceOfTheBagpipe);
                    game.AudioOutput.Volume = volume;
                    ShowCredits();
                });
            }));
        }

        static readonly ImmutableDictionary<GameLanguage, List<string>> LanguageDependentStrings = new Dictionary<GameLanguage, List<string>>
        {
            { GameLanguage.German, new List<string>
                {
                    "Es war ein fantastisches Abenteuer, doch nun muss auch ich Lebewohl sagen.",
                    "Die Zwerge in Gemstone brauchen Freiwillige beim Aufbau ihrer Stadt.",
                    "Ich hoffe wir werden uns wiedersehen. Gute Reise mein Freund!",
                    "$^...",
                    "$^Nicht so schnell ~HERO~!",
                    "$^Wer bist du?",
                    "Mein Name ist ~INK 17~Pyrdacor~INK 31~. Ich habe nicht viel Zeit.",
                    "Aber so viel sei gesagt: Das Abenteuer ist noch nicht vorbei.",
                    "$^Was meinst du damit?",
                    "$^~INK 17~Der dritte Teil der Amber-Triologie~INK 31~ ist geplant.",
                    "$^Krass!",
                    "Danke, dass du ~INK 22~Ambermoon~INK 31~ gespielt hast! Ich hoffe du hattest Spaß."
                }
            },
            { GameLanguage.English, new List<string>
                {
                    "It was an amazing adventure but now I have to say Goodbye.",
                    "The dwarfs of Gemstone need volunteers to rebuild their capital.",
                    "I hope we see each other again. Have a good trip my friend!",
                    "$^...",
                    "$^Not so fast ~HERO~!",
                    "$^Who are you?",
                    "My name is ~INK 17~Pyrdacor~INK 31~. I don't have much time.",
                    "But I can tell you this: The adventure is not over yet.",
                    "$^What are you talking about?",
                    "$^~INK 17~The third part of the Amber trilogy~INK 31~ is planned.",
                    "$^Awesome!",
                    "Thank you for playing ~INK 22~Ambermoon~INK 31~! I hope you had fun."
                }
            },
            { GameLanguage.French, new List<string>
                {
                    "Ce fut une aventure extraordinaire, mais je dois maintenant dire au revoir..",
                    "Les nains de Gemstone ont besoin de volontaires pour reconstruire leur capitale.",
                    "J'espère que nous nous reverrons. Bon voyage mon ami !",
                    "$^...",
                    "$^Pas si vite ~HERO~!",
                    "$^Qui êtes-vous ?",
                    "Je m'appelle ~INK 17~Pyrdacor~INK 31~. Je n'ai pas beaucoup de temps.",
                    "Mais je peux vous dire ceci : L'aventure n'est pas encore terminée.",
                    "$^De quoi parlez-vous ?",
                    "$^~INK 17~Le troisième volet de la trilogie Amber~INK 31~ est prévu.",
                    "$^Épatant !",
                    "Merci d'avoir joué à ~INK 22~Ambermoon~INK 31~ ! J'espère que vous vous êtes bien amusés."
                }
            },
            { GameLanguage.Polish, new List<string>
                {
                    "To była niesamowita przygoda, ale teraz muszę się pożegnać.",
                    "Krasnoludy z Gemstone potrzebują ochotników do odbudowy swojej stolicy.",
                    "Mam nadzieję, że jeszcze się spotkamy. Udanej podróży przyjacielu!",
                    "$^...",
                    "$^Nie tak szybko ~HERO~!",
                    "$^Kim jesteś?",
                    "Moje imię to ~INK 17~Pyrdacor~INK 31~. Nie mam zbyt wiele czasu.",
                    "Ale mogę powiedzieć jedno: Przygoda jeszcze się nie skończyła.",
                    "$^O czym ty mówisz?",
                    "$^Planowana jest ~INK 17~Trzecia część trylogii Amber~INK 31~.",
                    "$^ Wspaniale!",
                    "Dziękuję za grę w ~INK 22~Ambermoon~INK 31~! Mam nadzieję, że dobrze się bawiliście."
                }
            },
            { GameLanguage.Czech, new List<string>
	            {
					"Bylo to úžasné dobrodružství, ale teď se musím rozloučit.",
					"Trpaslíci z Gemstone potřebují dobrovolníky na obnovu svého hlavního města.",
					"Doufám, že se ještě uvidíme. Šťastnou cestu, příteli!",
					"$^...",
					"$^Ne tak rychle ~HERO~!",
					"$^Kdo jsi?",
					"Jmenuji se ~INK 17~Pyrdacor~INK 31~. Nemám mnoho času.",
                    "Ale mohu vám říci toto: Dobrodružství ještě nekončí.",
					"$^O čem to mluvíš?",
					"$^~INK 17~Je v plánu třetí část~INK 31~ trilogie Amber.",
					"$^Úžasné!",
					"Děkuji, že jsi si zahrál ~INK 22~Ambermoon~INK 31~! Doufám, že jsi se bavil."
				}
            },
            { GameLanguage.Spanish, new List<string>
                {
                    "Ha sido una aventura increíble, pero ahora tengo que despedirme.",
                    "Los enanos de Gemstone necesitan voluntarios para reconstruir su capital.",
                    "Espero que volvamos a vernos. ¡Buen viaje, amigo mío!",
                    "$^...",
                    "$^¡No tan deprisa, ~HERO~!",
                    "$^¿Quién eres?",
                    "Me llamo ~INK 17~Pyrdacor~INK 31~. No tengo mucho tiempo.",
                    "Pero te diré una cosa: La aventura aún no ha terminado.",
                    "$^¿De qué estás hablando?",
                    "$^~INK 17~La tercera parte de la trilogía Amber~INK 31~ está planeada.",
                    "$^¡Genial!",
                    "¡Gracias por jugar a ~INK 22~Ambermoon~INK 31~! Espero que te hayas divertido."
                }
            }
		}.ToImmutableDictionary();

        readonly Queue<KeyValuePair<TimeSpan, IAction>> actions = new Queue<KeyValuePair<TimeSpan, IAction>>();

        void AddAction(TimeSpan time, IAction action) => actions.Enqueue(KeyValuePair.Create(time, action));

        public void Start()
        {
            // Load initial save but use current game hero portrait and name.
            var hero = savegame.PartyMembers[1];
            game.LoadInitialCustom(hero.Name, hero.Gender == Gender.Female, hero.PortraitIndex, newSavegame =>
            {
                // Add Egil to second slot
                newSavegame.CurrentPartyMemberIndices[1] = 8;
                // Place ship at the docks
                newSavegame.TransportLocations[0].MapIndex = 156;
                newSavegame.TransportLocations[0].Position = new Position(12, 33);
                newSavegame.TransportLocations[0].TravelType = TravelType.Ship;
                // Place horse on the docks
                newSavegame.TransportLocations[1].MapIndex = 156;
                newSavegame.TransportLocations[1].Position = new Position(16, 33);
                newSavegame.TransportLocations[1].TravelType = TravelType.Horse;
                // Place the player on the docks
                newSavegame.CurrentMapIndex = 156;
                newSavegame.CurrentMapX = 13;
                newSavegame.CurrentMapY = 33;
                newSavegame.CharacterDirection = CharacterDirection.Left;
                // Set to day
                newSavegame.Hour = 13;
                newSavegame.Minute = 37;
                newSavegame.HoursWithoutSleep = 0;
                // Activate all special items
                newSavegame.SpecialItemsActive = 0xffff;
            }, () =>
            {
                StopGame();
                game.AddTimedEvent(TimeSpan.FromSeconds(2), ProcessActions);
            });
            void StopGame()
            {
                game.Pause();
                game.StartSequence();
            }
            StopGame();
            game.CursorType = CursorType.None;
            game.PlayMusic(Song.Ship);
        }

        void ShowCredits()
        {
            game.Pause();
            game.StartSequence();
            game.CursorType = CursorType.None;
            credits = new Credits(renderView, layout, preAction =>
            {
                credits = null;
                game.SetClickHandler(() =>
                {
                    preAction?.Invoke();
                    game.NewGame(true);
                });
                game.EndSequence();
            });
        }

        public void Update(double deltaTime)
        {
            credits?.Update(deltaTime);
        }

        void Clear(bool keepEagle = false)
        {
            foreach (var text in texts)
                text.Destroy();
            foreach (var image in images)
                image.Delete();
            foreach (var area in areas)
                area.Delete();
            foreach (var popup in popups)
                popup.Destroy();
            foreach (var panel in panels)
                panel.Destroy();

            texts.Clear();
            images.Clear();
            areas.Clear();
            popups.Clear();
            panels.Clear();

            if (!keepEagle)
            {
                eagle?.Delete();
                eagle = null;
            }
        }

        void RemoveTexts()
        {
            foreach (var text in texts)
                text.Destroy();

            texts.Clear();
        }

        void ProcessActions()
        {
            if (actions.Count != 0)
            {
                var action = actions.Dequeue();

                void RunAction() => action.Value.Run(this, ProcessActions);

                if (action.Key == TimeSpan.Zero)
                    game.ExecuteNextUpdateCycle(RunAction);
                else
                    game.AddTimedEvent(action.Key, RunAction);
            }
            else
            {
                // Note: Finished handling is done by the last action which starts the credits.
            }
        }

        void AddImage(Layer layer, uint index, Rect rect, byte displayLayer = 0,
            byte? paletteIndex = null, bool withPortraitBackground = false)
        {
            if (withPortraitBackground)
            {
                images.Add(layout.AddSprite(rect, Graphics.UICustomGraphicOffset + (uint)UICustomGraphic.PortraitBackground,
                    (byte)(renderView.GraphicInfoProvider.PrimaryUIPaletteIndex + 3 - 1), displayLayer));
            }

            images.Add(layout.AddSprite(rect, index, paletteIndex ?? game.PrimaryUIPaletteIndex,
                withPortraitBackground ? (byte)(displayLayer + 1) : displayLayer, null, null, layer));
        }

        Popup AddPopup(Position position, int columns, int rows)
        {
            var popup = new Popup(game, renderView, position, columns, rows,
                false, 0);

            popups.Add(popup);

            return popup;
        }

        UIText AddText(IText text, Rect rect, TextColor color, TextAlign textAlign = TextAlign.Left, byte displayLayer = 0)
        {
            var uiText = layout.AddText(rect, text, color, textAlign, displayLayer);
            uiText.PaletteIndex = game.PrimaryUIPaletteIndex;
            texts.Add(uiText);
            return uiText;
        }

        interface IAction
        {
            void Run(CustomOutro outro, Action finished);
        }

        class ShowConversationPortraitAction(uint portraitIndex, Position position) : IAction
        {
            readonly uint portraitIndex = portraitIndex;
            readonly Rect rect = new(position, new Size(32, 32));

            public void Run(CustomOutro outro, Action finished)
            {
                outro.AddPopup(rect.Position - new Position(15, 16), 11, 4);
                outro.AddImage(Layer.UI, Graphics.PortraitOffset + portraitIndex - 1, rect, Popup.BaseDisplayLayer + 2, null, true);
                finished?.Invoke();
            }
        }

        class ClearAction : IAction
        {
            public void Run(CustomOutro outro, Action finished)
            {
                outro.Clear(true);
                finished?.Invoke();
            }
        }

        class CustomAction(Action<Action> action) : IAction
        {
            public void Run(CustomOutro outro, Action finished)
            {
                action?.Invoke(finished);
            }
        }

        class ShowConversationTextAction(Rect rect, string text, int millisecondsPerCharacter,
            TextColor textColor) : IAction
        {
            readonly Rect rect = new(rect);

            public void Run(CustomOutro outro, Action finished)
            {
                outro.RemoveTexts();

                int processedLines = 0;
                int processedLineCharacters = 1;
                int processedTextLength = 1;
                var textRect = rect.CreateShrinked(2);
                var clip = outro.layout.GetTextRect(textRect.Position, new Size(Global.GlyphWidth, Global.GlyphLineHeight));
                var wrappedText = outro.game.ProcessText(text, textRect);
                UIText[] texts = new UIText[wrappedText.LineCount];
                var position = new Position(textRect.Position);
                int totalLength = wrappedText.GlyphIndices.Count(c => c < (byte)SpecialGlyph.NewLine);
                int lineSize = wrappedText.Lines[0].Count(c => c < (byte)SpecialGlyph.NewLine);
                var currentTextColor = textColor;

                for (int i = 0; i < wrappedText.LineCount; ++i)
                {
                    var textLine = outro.renderView.TextProcessor.GetLines(wrappedText, i, 1);
                    texts[i] = outro.AddText(textLine, new Rect(position, new Size(textRect.Width, Global.GlyphLineHeight)),
                        currentTextColor, TextAlign.Left, Popup.BaseDisplayLayer + 4);
                    texts[i].Visible = i == 0;
                    texts[i].Clip(clip);
                    clip = clip.CreateModified(0, Global.GlyphLineHeight, 0, 0);
                    if (i == 0)
                        clip.Size.Width = 0;
                    position.Y += Global.GlyphLineHeight;
                    var colorChange = textLine.GlyphIndices.LastOrDefault(c => c >= (byte)SpecialGlyph.FirstColor);
                    if (colorChange != 0)
                        currentTextColor = (TextColor)(colorChange - SpecialGlyph.FirstColor);
                }

                if (lineSize <= 1) // First line already processed?
                {
                    ++processedLines;
                    processedLineCharacters = 0;

                    if (wrappedText.LineCount == 1)
                    {
                        finished?.Invoke();
                        return;
                    }

                    lineSize = wrappedText.Lines[1].Count(c => c < (byte)SpecialGlyph.NewLine);

                    if (lineSize == 0)
                    {
                        finished?.Invoke();
                        return;
                    }

                    texts[1].Visible = true;
                }

                DrawNextCharacter();

                void DrawNextCharacter()
                {
                    if (processedTextLength == totalLength)
                        finished?.Invoke();
                    else
                    {
                        ++processedTextLength;
                        texts[processedLines].IncreaseClipWidth(Global.GlyphWidth);

                        if (++processedLineCharacters == lineSize)
                        {
                            ++processedLines;
                            processedLineCharacters = 0;
                            if (processedLines < texts.Length)
                            {
                                texts[processedLines].Visible = true;
                                lineSize = wrappedText.Lines[processedLines].Count(c => c < (byte)SpecialGlyph.NewLine);
                            }
                        }

                        outro.game.AddTimedEvent(TimeSpan.FromMilliseconds(millisecondsPerCharacter), DrawNextCharacter);
                    }
                }
            }
        }
    }
}
