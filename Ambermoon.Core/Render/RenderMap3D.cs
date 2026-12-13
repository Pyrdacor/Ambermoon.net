/*
 * RenderMap3D.cs - Handles 3D map rendering
 *
 * Copyright (C) 2020-2026  Robert Schneckenhaus <robert.schneckenhaus@web.de>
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

using Ambermoon;
using Ambermoon.Data;
using Ambermoon.Data.Enumerations;
using Ambermoon.Geometry;
using System;
using System.Collections.Generic;
using System.Linq;
using static Ambermoon.Data.Map.CharacterReference;

namespace Ambermoon.Render
{
    internal class RenderMap3D
    {
        class MapObject
        {
            readonly RenderMap3D map;
            readonly ISurface3D surface;
            readonly uint objectIndex;
            readonly uint numFrames;
            readonly uint ticksPerFrame;
            readonly bool alternateAnimation;
            readonly bool noAnimation;
            bool animateForward = true;

            public MapObject(RenderMap3D map, ISurface3D surface,
                uint objectIndex, bool alternateAnimation, bool noAnimation,
                uint numFrames, float fps = 1.0f)
            {
                this.surface = surface;
                this.map = map;
                this.objectIndex = objectIndex;
                this.alternateAnimation = alternateAnimation;
                this.noAnimation = noAnimation;
                this.numFrames = numFrames;
                ticksPerFrame = Math.Max(1, (uint)Util.Round(GameCore.TicksPerSecond / Math.Max(0.001f, fps)));
            }

            public void Destroy()
            {
                surface?.Delete();
            }

            public void Update(uint ticks)
            {
                if (numFrames <= 1 || !surface.Visible)
                    return;

                uint frame;

                if (noAnimation)
                {
                    frame = numFrames / 2;
                }
                else
                {
                    frame = ticks / ticksPerFrame;

                    if (alternateAnimation)
                    {
                        if (animateForward && (frame / numFrames) % 2 == 1)
                            animateForward = false;
                        else if (!animateForward && (frame / numFrames) % 2 == 0)
                            animateForward = true;
                        frame %= numFrames;
                        if (!animateForward)
                            frame = numFrames - frame - 1;
                    }
                    else
                        frame %= numFrames;
                }

                // TODO: If this layer is scaled, this won't work anymore.
                surface.TextureAtlasOffset = map.GetObjectTextureOffset(objectIndex) +
                    new Position((int)(frame * surface.TextureWidth), 0);
            }
        }

        class MapCharacter : IMapCharacter
        {
            readonly GameCore game;
            readonly RenderMap3D map;
            readonly ISurface3D surface;
            readonly uint characterIndex;
            readonly uint numFrames;
            readonly uint ticksPerFrame;
            readonly Map.CharacterReference characterReference;
            readonly uint textureIndex;
            readonly Labdata.ObjectPosition objectPosition;
            readonly bool alternateAnimation;
            readonly bool noAnimation;
            bool active = true;
            bool animateForward = true;
            uint lastInteractionTicks = 0;
            // This is used to avoid multiple monster encounters in the same update frame (e.g. 2 monsters move onto the player at the same time).
            static bool interacting = false;
            readonly Character3D character3D;
            readonly List<MapCharacter> children = new(7);
            readonly MapCharacter? parent = null;
            public Tileset.TileFlags TileFlags => characterReference?.TileFlags ?? Tileset.TileFlags.None;
            public CharacterType? Type => characterReference?.Type;
            public uint EventId => characterReference?.EventIndex ?? 0;
            public uint MapObjectIndex => characterReference?.GraphicIndex ?? 0;

            public static void Reset() => interacting = false;

            public void ResetLastInteractionTime() => lastInteractionTicks = game.CurrentTicks;

            public void ResetMovementTimer() => character3D?.ResetMovementTimer();

            public MapCharacter(GameCore game, RenderMap3D map, ISurface3D surface,
                uint characterIndex, Map.CharacterReference characterReference,
                Labdata.ObjectPosition objectPosition, uint textureIndex, MapCharacter? parent,
                bool alternateAnimation, bool noAnimation, uint numFrames, float fps = 1.0f)
            {
                this.game = game;
                this.surface = surface;
                this.map = map;
                this.characterIndex = characterIndex;
                this.numFrames = numFrames;
                ticksPerFrame = Math.Max(1, (uint)Util.Round(GameCore.TicksPerSecond / Math.Max(0.001f, fps)));
                this.characterReference = characterReference;
                this.textureIndex = textureIndex;
                this.objectPosition = objectPosition;
                this.alternateAnimation = alternateAnimation;
				this.noAnimation = noAnimation;
				this.parent = parent;
                if (parent != null)
                    character3D = parent.character3D;
                else
                {
                    character3D = new Character3D(game);
                    character3D.RandomMovementRequested += MoveRandom;
                    character3D.MoveRequested += TestPossibleCharacterMovement;
                    ResetPosition(game.GameTime!);
                }
            }

            public void AddChild(MapCharacter child)
            {
                children.Add(child);
            }

            /// <summary>
            /// Object texture indices of this character and its sub-objects (used by the light info cheat).
            /// </summary>
            public IEnumerable<uint> TextureIndices => children.Select(c => c.textureIndex).Prepend(textureIndex);

            public bool IsVisible => surface.Visible;

            /// <summary>
            /// Adds the light sources (realistic lighting) of this character and its sub-objects
            /// if they are currently visible (e.g. lamps which are only shown at some daytimes).
            /// </summary>
            public void CollectLightSources(List<WorldLightSource> lightSources)
            {
                if (surface.Visible && LightSources.TryGetObject3DLight(textureIndex, out var info))
                {
                    bool floorObject = objectPosition.Object.Flags.HasFlag(Tileset.TileFlags.Floor);
                    float y = floorObject ? surface.Y + 0.05f : surface.Y - 0.4f * surface.Height;
                    lightSources.Add(new WorldLightSource(surface.X, y, surface.Z, info, (int)(characterIndex * 7919 + textureIndex * 31), true));
                }

                foreach (var child in children)
                    child.CollectLightSources(lightSources);
            }

            public void Destroy()
            {
                children.ForEach(c => c?.Destroy());
                children.Clear();
                surface?.Delete();
            }

            public bool Active
            {
                get => parent?.Active ?? active;
                set
                {
                    if (parent != null)
                        return;

                    if (active == value)
                        return;

                    active = value;
                    bool visible = active && HasValidPosition;
                    surface.Visible = visible;
                    children.ForEach(c =>
                    {
                        c.active = active;
                        c.surface.Visible = visible;
                    });
                }
            }

            public bool HasValidPosition => Position != null && Position.X != 0 && Position.Y != 0;

            public void Pause()
            {
                if (parent == null)
                    character3D.Paused = true;
            }

            public void Resume()
            {
                if (parent == null)
                    character3D.Paused = false;
            }

            public Position Position
            {
                get => character3D.Position;
                set
                {
                    character3D.Place((uint)value.X, (uint)value.Y, false);
                    UpdatePosition();
                }
            }

            public void ResetPosition(ITime gameTime)
            {
                var position = new Position(characterReference.Positions.Count == 1
                    ? characterReference.Positions[0]
                    : characterReference.Positions[(int)gameTime.TimeSlot % characterReference.Positions.Count]);
                position.Offset(-1, -1); // positions are 1-based
                Position = position;
                ResetFrame();

                children.ForEach(child => child.ResetPosition(gameTime));
            }

            void ResetFrame()
            {
                uint frame = numFrames / 2;

                // TODO: If this layer is scaled, this won't work anymore.
                surface.TextureAtlasOffset = map.GetObjectTextureOffset(textureIndex) +
                    new Position((int)(frame * surface.TextureWidth), 0);
            }

            static float GetDistance(float x1, float y1, float x2, float y2)
            {
                float diffX = x2 - x1;
                float diffY = y2 - y1;
                return (float)Math.Sqrt(diffX * diffX + diffY * diffY);
            }

            public bool CheckDeactivation(uint deactivatedEventIndex)
            {
                if (characterReference.EventIndex == deactivatedEventIndex)
                {
                    if (Active && characterReference.Type == CharacterType.MapObject)
                        Deactivate();
                    return true;
                }

                return false;
            }

            void Deactivate()
            {
                Active = false;
                game.CurrentSavegame!.SetCharacterBit(map.Map!.Index, characterIndex, true);

                if (game.CurrentMapCharacter == this)
                    game.CurrentMapCharacter = null;
            }

            public bool Interact(EventTrigger trigger, bool bed)
            {
                if (parent != null || !Active || character3D.Paused)
                    return false;

                game.CurrentMapCharacter = null;

                bool TriggerCharacterEvents(uint eventIndex)
                {
                    if ((long)game.CurrentTicks - lastInteractionTicks < GameCore.TicksPerSecond)
                        return false;

                    var @event = map.Map.EventList[(int)eventIndex - 1];

                    if (@event is ConditionEvent conditionEvent)
                    {
                        switch (conditionEvent.TypeOfCondition)
                        {
                            case ConditionEvent.ConditionType.Eye:
                                if (trigger != EventTrigger.Eye)
                                    return false;
                                @event = conditionEvent.Next;
                                trigger = EventTrigger.Always;
                                break;
                            case ConditionEvent.ConditionType.Hand:
                                if (trigger != EventTrigger.Hand)
                                    return false;
                                @event = conditionEvent.Next;
                                trigger = EventTrigger.Always;
                                break;
                            case ConditionEvent.ConditionType.UseItem:
                            {
                                if (trigger < EventTrigger.Item0)
                                    return false;
                                var itemIndex = (uint)trigger - (uint)EventTrigger.Item0;
                                if (conditionEvent.ObjectIndex != itemIndex)
                                    return false;
                                @event = conditionEvent.Next;
                                trigger = EventTrigger.Always;
                                break;
                            }
                        }
                    }
                    lastInteractionTicks = uint.MaxValue;
                    interacting = true;
                    game.CurrentMapCharacter = this;
                    var position = game.RenderPlayer.Position;
                    return EventExtensions.TriggerEventChain(map.Map, game, trigger, (uint)position.X, (uint)position.Y, @event, true);
                }

                if (characterReference.Type == CharacterType.Monster)
                {
                    if (trigger == EventTrigger.Move)
                    {
                        if ((long)game.CurrentTicks - lastInteractionTicks < GameCore.TicksPerSecond)
                            return false;

                        if (game.Teleporting || game.Map != map.Map)
                            return false;

                        if (game.Fading || game.PopupActive || game.CurrentWindow.Window != UI.Window.MapView)
                            return false;

                        // First set this to max so we won't trigger this again while we are interacting.
                        lastInteractionTicks = uint.MaxValue;
                        interacting = true;
                        game.CurrentMapCharacter = this;

                        // Turn the player towards the monster.
                        var player3D = (game.RenderPlayer as Player3D)!;
                        player3D.TurnTowards(character3D.RealPosition);
                        Geometry.Geometry.CameraToMapPosition(map.Map!, player3D.Camera.X, player3D.Camera.Z, out float mapX, out float mapY);
                        var playerPosition = new FloatPosition(mapX - 0.5f * Global.DistancePerBlock, mapY - 0.5f * Global.DistancePerBlock);
                        var distance = GetDistance(playerPosition.X, playerPosition.Y, character3D.RealPosition.X, character3D.RealPosition.Y);
                        float extrude = surface.Extrude = (-BlockSize / 10.0f) * Math.Max(0.0f, 1.0f - distance) * Global.DistancePerBlock / BlockSize;
                        children.ForEach(c =>
                        {
                            if (!c.TileFlags.HasFlag(Tileset.TileFlags.Floor))
                                extrude -= ExtrudeStep;
                            c.surface.Extrude = extrude;
                        });
                        void RestoreExtrude()
                        {
                            float extrude = surface.Extrude = 8.0f * ExtrudeStep;
                            children.ForEach(c =>
                            {
                                if (!c.TileFlags.HasFlag(Tileset.TileFlags.Floor))
                                    extrude -= ExtrudeStep;
                                c.surface.Extrude = extrude;
                            });
                        }
                        void StartBattle(bool failedEscape)
                        {
                            game.StartBattle(characterReference.Index, failedEscape, (uint)game.PartyPosition.X, (uint)game.PartyPosition.Y, battleEndInfo =>
                            {
                                lastInteractionTicks = game.CurrentTicks;
                                interacting = false;
                                game.CurrentMapCharacter = null;

                                if (battleEndInfo.MonstersDefeated)
                                {
                                    Deactivate();
                                }
                                else
                                {
                                    RestoreExtrude();
                                    character3D.ResetMovementTimer();
                                }
                            }, characterReference.CombatBackgroundIndex);
                        }
                        game.ShowDecisionPopup(game.DataNameProvider.WantToFightMessage, response =>
                        {
                            if (response == PopupTextEvent.Response.Yes)
                            {
                                StartBattle(false);
                            }
                            else
                            {
                                var attributes = game.CurrentPartyMember!.Attributes;
                                var dex = attributes[Data.Attribute.Dexterity].TotalCurrentValue;
                                var luk = attributes[Data.Attribute.Luck].TotalCurrentValue;
                                if (game.RandomInt(0, 149) >= dex + luk)
                                {
                                    StartBattle(true);
                                }
                                else
                                {
                                    // successfully fled
                                    RestoreExtrude();
                                    lastInteractionTicks = game.CurrentTicks;
                                    interacting = false;
                                    game.CurrentMapCharacter = null;
                                    character3D.ResetMovementTimer();
                                }
                            }
                        }, 2, 0, TextAlign.Left, false);

                        return true;
                    }
                }
                else
                {
                    if (characterReference.CharacterFlags.HasFlag(Flags.TextPopup))
                    {
                        if (characterReference.EventIndex != 0 && game.CurrentSavegame!.IsEventActive(map.Map!.Index, characterReference.EventIndex - 1))
                        {
                            return TriggerCharacterEvents(characterReference.EventIndex);
                        }
                        else if (trigger == EventTrigger.Eye)
                        {
                            // Popup NPCs can't be looked at but only talked to.
                            return false;
                        }
                        else if (trigger == EventTrigger.Mouth)
                        {
                            game.QuestLog?.CheckTextPopupNPC(map.Map!.Index, characterIndex);
                            ShowPopup(map.Map!.GetText((int)characterReference.Index, game.DataNameProvider.TextBlockMissing));
                            return true;
                        }

                        return false;
                    }

                    bool HandleConversation(IConversationPartner conversationPartner)
                    {
                        if (trigger == EventTrigger.Eye)
                        {
                            game.ShowTextPopup(game.ProcessText(conversationPartner.Texts[conversationPartner.LookAtTextIndex]), null);
                            return true;
                        }
                        else if (trigger == EventTrigger.Mouth || (trigger == EventTrigger.Move && characterReference.NPCTalksToYou))
                        {
                            if (conversationPartner == null)
                                throw new AmbermoonException(ExceptionScope.Data, "Invalid NPC or party member index.");

                            trigger = EventTrigger.Mouth; // important if the NPC talks to you

                            conversationPartner.ExecuteEvents(game, trigger, characterIndex);
                            return true;
                        }
                        else
                        {
                            return false;
                        }
                    }

                    switch (characterReference.Type)
                    {
                        case CharacterType.PartyMember:
                            return HandleConversation(game.CurrentSavegame!.PartyMembers[characterReference.Index]);
                        case CharacterType.NPC:
                            return HandleConversation(game.CharacterManager.GetNPC(characterReference.Index));
                        case CharacterType.MapObject:
                            if (characterReference.EventIndex != 0 && game.CurrentSavegame!.IsEventActive(map.Map!.Index, characterReference.EventIndex - 1))
                                return TriggerCharacterEvents(characterReference.EventIndex);
                            break;
                    }
                }

                return false;
            }

            void ShowPopup(string text)
            {
                game.ShowMessagePopup(text, null, TextAlign.Left);
            }

            void UpdatePosition()
            {
                map.UpdateCharacterSurfaceCoordinates(character3D.RealPosition, surface, objectPosition);

                bool visible = active && HasValidPosition;
                surface.Visible = visible;
                children.ForEach(c => c.surface.Visible = visible);
            }

            void UpdateCurrentMovement(uint ticks)
            {
                if (!character3D.Moving && characterReference.Type != CharacterType.MapObject)
                    ResetFrame();
                else
                {
                    if (surface.Visible && numFrames > 1)
                    {
						uint frame;

                        if (noAnimation)
                        {
                            frame = numFrames / 2;
                        }
                        else
                        {
                            frame = ticks / ticksPerFrame;

                            if (alternateAnimation)
                            {
                                var cycle = (frame / numFrames) % 2;

                                if (animateForward && cycle == 1)
                                    animateForward = false;
                                else if (!animateForward && cycle == 0)
                                    animateForward = true;
                                frame %= numFrames;
                                if (!animateForward)
                                    frame = numFrames - frame - 1;
                            }
                            else
                                frame %= numFrames;
                        }

                        // TODO: If this layer is scaled, this won't work anymore.
                        surface.TextureAtlasOffset = map.GetObjectTextureOffset(textureIndex) +
                            new Position((int)(frame * surface.TextureWidth), 0);
                    }
                }

                children.ForEach(c => c.UpdateCurrentMovement(ticks));

                UpdatePosition();                
            }

            bool TestPathCollision(FloatPosition position, List<uint> blockingTiles)
            {
                var testPosition = Position * Global.DistancePerBlock;

                bool TestRoundedPosition(Position position)
                {
                    uint blockIndex = (uint)(position.X + position.Y * map.Map!.Width);
                    return blockingTiles.Contains(blockIndex);
                }

                while (true)
                {
                    if (testPosition.GetMaxDistance(position) < Global.DistancePerBlock / 4)
                        return false;

                    var distance = position - testPosition;

                    if (distance.X < -Global.DistancePerBlock / 8)
                        testPosition.X -= Global.DistancePerBlock / 4;
                    else if (distance.X > Global.DistancePerBlock / 8)
                        testPosition.X += Global.DistancePerBlock / 4;

                    if (distance.Y < -Global.DistancePerBlock / 8)
                        testPosition.Y -= Global.DistancePerBlock / 4;
                    else if (distance.Y > Global.DistancePerBlock / 8)
                        testPosition.Y += Global.DistancePerBlock / 4;

                    var roundedTestPosition = testPosition.Round(1.0f / Global.DistancePerBlock);

                    if (TestRoundedPosition(roundedTestPosition))
                    {
                        // If we are on the edge, test the other tile.
                        // Note: This might not work if Global.DistancePerBlock is no longer 1.0f.
                        float xFraction = testPosition.X - (int)testPosition.X;
                        float yFraction = testPosition.Y - (int)testPosition.Y;

                        if (Util.FloatEqual(Math.Abs(xFraction), 0.5f))
                        {
                            if ((int)testPosition.X == roundedTestPosition.X)
                            {
                                if (distance.X > 0)
                                    testPosition.X += Math.Sign(testPosition.X) * Global.DistancePerBlock / 2;
                            }
                            else
                            {
                                if (distance.X < 0)
                                    testPosition.X -= Math.Sign(testPosition.X) * Global.DistancePerBlock / 2;
                            }
                        }
                        if (Util.FloatEqual(Math.Abs(yFraction), 0.5f))
                        {
                            if ((int)testPosition.Y == roundedTestPosition.Y)
                            {
                                if (distance.Y > 0)
                                    testPosition.Y += Math.Sign(testPosition.Y) * Global.DistancePerBlock / 2;
                            }
                            else
                            {
                                if (distance.Y < 0)
                                    testPosition.Y -= Math.Sign(testPosition.Y) * Global.DistancePerBlock / 2;
                            }
                        }

                        roundedTestPosition = testPosition.Round(1.0f / Global.DistancePerBlock);

                        if (TestRoundedPosition(roundedTestPosition))
                            return true;
                    }
                    else if (roundedTestPosition.X != Position.X && roundedTestPosition.Y != Position.Y)
                    {
                        // Don't allow looking through adjacent diagonal blocks.
                        if (distance.X < 0)
                        {
                            // Looking left

                            if (distance.Y < 0)
                            {
                                // Looking up left
                                // Test position is in the upper left quadrant.
                                //   \[ ]
                                // [ ]\
                                if (TestRoundedPosition(roundedTestPosition + new Position(1, 0)) &&
                                    TestRoundedPosition(roundedTestPosition + new Position(0, 1)))
                                    return true; // Block if both adjacent blocks are blocking.
                            }
                            else if (distance.Y > 0)
                            {
                                // Looking down left
                                // Test position is in the lower left quadrant.
                                // [ ]/
                                //   /[ ]
                                if (TestRoundedPosition(roundedTestPosition + new Position(1, 0)) &&
                                    TestRoundedPosition(roundedTestPosition + new Position(0, -1)))
                                    return true; // Block if both adjacent blocks are blocking.
                            }
                        }
                        else if (distance.X > 0)
                        {
                            // Looking right

                            if (distance.Y < 0)
                            {
                                // Looking up right
                                // Test position is in the upper right quadrant.
                                // [ ]/
                                //   /[ ]
                                if (TestRoundedPosition(roundedTestPosition + new Position(-1, 0)) &&
                                    TestRoundedPosition(roundedTestPosition + new Position(0, 1)))
                                    return true; // Block if both adjacent blocks are blocking.
                            }
                            else if (distance.Y > 0)
                            {
                                // Looking down right
                                // Test position is in the lower right quadrant.
                                //   \[ ]
                                // [ ]\
                                if (TestRoundedPosition(roundedTestPosition + new Position(-1, 0)) &&
                                    TestRoundedPosition(roundedTestPosition + new Position(0, -1)))
                                    return true; // Block if both adjacent blocks are blocking.
                            }
                        }
                    }
                }
            }

            bool CanSee(FloatPosition position)
            {
                return !TestPathCollision(position, map.monsterBlockSightBlocks);
            }

            bool TestPossibleCharacterMovement(FloatPosition position)
            {
                var roundedPosition = position.Round(1.0f / Global.DistancePerBlock);
                uint blockIndex = (uint)(roundedPosition.X + roundedPosition.Y * map.Map!.Width);

                if (map.characterBlockingBlocks[characterReference.CollisionClass].Contains(blockIndex) ||
                    map.EventBlocksCharacter(roundedPosition))
                    return false;

                // Note: This is only used for monsters.
                var collisionInfo = map.GetCollisionDetectionInfoForMonsterFromPositions
                (
                    characterReference.CollisionClass,
                    Position,
                    roundedPosition
                );

                var lastX = character3D.RealPosition.X;
                var lastY = map.Map.Height * Global.DistancePerBlock - character3D.RealPosition.Y;
                var newX = position.X;
                var newY = map.Map.Height * Global.DistancePerBlock - position.Y;

                return !collisionInfo.TestCollision(lastX, lastY, newX, newY, Player3D.CollisionRadius, false);
            }

            void MoveRandom()
            {
                Position? newPosition = null;

                for (int i = 0; i < 10; ++i)
                {
                    newPosition = new Position(Position.X + game.RandomInt(-1, 1), Position.Y + game.RandomInt(-1, 1));

                    if (newPosition == Position)
                        continue;

                    var collisionPosition = new Position(newPosition.X, newPosition.Y);

                    if (collisionPosition.X < 0 || collisionPosition.X >= map.Map!.Width)
                        continue;

                    if (collisionPosition.Y < 0 || collisionPosition.Y >= map.Map.Height)
                        continue;

                    uint blockIndex = (uint)(newPosition.X + newPosition.Y * map.Map.Width);

                    if (!map.characterBlockingBlocks[characterReference.CollisionClass].Contains(blockIndex) &&
                        !map.EventBlocksCharacter(newPosition))
                        break;

                    newPosition = null;
                }

                if (newPosition != null)
                    character3D.MoveToTile((uint)newPosition.X, (uint)newPosition.Y);
            }

            public void Update(uint ticks, ITime gameTime, FloatPosition playerPosition)
            {
                if (!Active || character3D.Paused || parent != null)
                    return;

                var distance = GetDistance(playerPosition.X, playerPosition.Y, character3D.RealPosition.X, character3D.RealPosition.Y) / Global.DistancePerBlock;
                var obj = map.labdata!.Objects[(int)characterReference.GraphicIndex - 1];
                var subObject = obj.SubObjects[0];
                var monsterRadius = 0.5f * subObject.Object.MappedTextureWidth / BlockSize;

                if (distance - monsterRadius < 0.5f)
                {
                    if (characterReference.Type == CharacterType.Monster)
                    {
                        // Monster has reached player -> interact/fight
                        game.MonsterSeesPlayer = true;
                        character3D.Stop(true);
                    }

                    if (!interacting && Interact(EventTrigger.Move, false))
                        return;
                }

                bool randomMovement = characterReference.CharacterFlags.HasFlag(Flags.RandomMovement);

                if (!randomMovement && characterReference.Type != CharacterType.Monster && !characterReference.Stationary)
                {
                    // Walk a given path every day time slot
                    uint lastTimeSlot = gameTime.TimeSlot == 0 ? 287 : gameTime.TimeSlot - 1;
                    var lastPosition = new Position(characterReference.Positions[(int)lastTimeSlot % characterReference.Positions.Count]);
                    var newPosition = new Position(characterReference.Positions[(int)gameTime.TimeSlot % characterReference.Positions.Count]);
                    if (newPosition.X != 0 && newPosition.Y != 0)
                        newPosition.Offset(-1, -1); // positions are 1-based
                    if (lastPosition.X == 0 && lastPosition.Y == 0)
                    {
                        if (newPosition.X == 0 && newPosition.Y == 0)
                            return; // Stay hidden

                        // Spawn at the new position
                        lastPosition = newPosition;
                    }
                    else
                    {
                        if (newPosition.X == 0 && newPosition.Y == 0)
                            lastPosition = newPosition;
                        else
                            lastPosition.Offset(-1, -1);
                    }
                    character3D.MoveToTile((uint)newPosition.X, (uint)newPosition.Y, lastPosition);
                }

                bool monster = characterReference.Type == CharacterType.Monster;
                bool canSeePlayer = (monster || characterReference.OnlyMoveWhenSeePlayer) && CanSee(playerPosition);

                if (monster && canSeePlayer)
                    game.MonsterSeesPlayer = true;

                character3D.Update(ticks, playerPosition, randomMovement, canSeePlayer,
                    characterReference.OnlyMoveWhenSeePlayer, monster);

                UpdateCurrentMovement(ticks);
            }
        }

        /// <summary>
        /// Scrollable texture sprite used for skies.
        /// </summary>
        class SkySprite
        {
            // The sky texture is 144 pixels wide. The immersive view is wider so more parts are needed.
            readonly List<ILayerSprite> sprites = [];

            public SkySprite(int y, Func<int, int, ILayerSprite> creator)
            {
                var sprite = creator(Global.Map3DViewX, Global.Map3DViewY + y);
                sprite.Visible = true;
                sprites.Add(sprite);
                int count = Global.Map3DViewWidth / sprite.Width + 2;

                for (int i = 1; i < count; ++i)
                {
                    sprite = creator(Global.Map3DViewX + i * sprite.Width, Global.Map3DViewY + y);
                    sprite.Visible = true;
                    sprites.Add(sprite);
                }
            }

            public void Destroy()
            {
                sprites.ForEach(sprite => sprite.Delete());
                sprites.Clear();
            }

            public void ScrollTo(int x)
            {
                if (sprites.Count == 0)
                    return;

                int width = sprites[0].Width;

                while (x <= -width)
                    x += width;
                while (x > 0)
                    x -= width;

                for (int i = 0; i < sprites.Count; ++i)
                    sprites[i].X = Global.Map3DViewX + x + i * width;
            }
        }

        // One full turn scrolls the sky by 8 sky widths (144 pixels each) in the default view.
        // The immersive view is higher, so the sky scrolls faster (it must be a multiple of 144).
        static int SkyScrollWidth => Math.Max(1, Util.Round(8.0f * Global.Map3DViewHeight / Global.DefaultMap3DViewHeight)) * 144;
        static int StarAreaWidth => SkyScrollWidth;

        public const int FloorTextureWidth = 64;
        public const int FloorTextureHeight = 64;
        public const int TextureWidth = 128;
        public const int TextureHeight = 80;
        public const float BlockSize = 512.0f;
        public const float ReferenceWallHeight = 341.0f; // 2/3 of block size -> 512
        // Each of the 8 subobjects is sorted in Z (the first has an extrude of 5% of the block size, the rest is lower).
        const float ExtrudeStep = 0.05f * Global.DistancePerBlock * 0.125f;
        readonly GameCore game;
        readonly ICamera3D? camera = null;
        readonly IMapManager? mapManager = null;
        readonly IGameRenderView? renderView = null;
        ITextureAtlas? textureAtlas = null;
        IColoredRect? floorColor = null;
        IColoredRect? ceilingColor = null;
        Color? baseFloorColor = null;
        Color? baseCeilingColor = null;
        List<IColoredRect>? skyColors = null;
        readonly List<KeyValuePair<Position, IColoredRect>> stars = [];
        SkySprite? horizonSprite = null;
        IColoredRect? horizonFog = null;
        ISurface3D? floor = null;
        ISurface3D? ceiling = null;
        Labdata? labdata = null;
        readonly List<uint>[] characterBlockingBlocks = new List<uint>[15]; // 15 collision classes
        readonly List<uint> monsterBlockSightBlocks = [];
        readonly Dictionary<uint, List<ICollisionBody>> blockCollisionBodies = [];
        readonly Dictionary<uint, List<ISurface3D>> walls = [];
        readonly Dictionary<uint, List<MapObject>> objects = [];
        /// <summary>
        /// Light sources (realistic lighting) by block index. Positions are in world space.
        /// </summary>
        readonly Dictionary<uint, List<WorldLightSource>> blockLightSources = [];

        internal readonly record struct WorldLightSource(float X, float Y, float Z, LightSourceInfo Info, int Seed, bool Moving = false);

        /// <summary>
        /// Changes whenever the static light sources (walls and objects of the map blocks) change.
        /// </summary>
        internal int StaticLightSourcesVersion { get; private set; } = 0;

        /// <summary>
        /// Changes whenever walls are added or removed (they block the light of the light sources).
        /// </summary>
        internal int LightBlockingVersion { get; private set; } = 0;

        /// <summary>
        /// Returns true if the map block contains a wall which blocks light.
        /// Transparent walls (like grates) let the light through.
        /// </summary>
        internal bool BlocksLight(int mapX, int mapY)
        {
            if (Map == null || labdata == null || mapX < 0 || mapY < 0 || mapX >= Map.Width || mapY >= Map.Height)
                return false;

            uint wallIndex = Map.Blocks[mapX, mapY].WallIndex;

            if (wallIndex == 0 || labdata.Walls.Count == 0)
                return false;

            return !labdata.Walls[(int)((wallIndex - 1) % (uint)labdata.Walls.Count)].Flags.HasFlag(Tileset.TileFlags.Transparency);
        }

        /// <summary>
        /// Light sources of the map blocks (walls and objects). They never move.
        /// </summary>
        internal IEnumerable<WorldLightSource> StaticLightSources => blockLightSources.Values.SelectMany(lights => lights);

        /// <summary>
        /// Self-illumination of a billboard which emits light.
        /// </summary>
        internal static float EmissiveFor(LightSourceInfo info) => info.Glow >= 0.0f ? Math.Min(info.Glow, 1.0f)
            : Math.Clamp(info.Intensity * Math.Max(info.R, Math.Max(info.G, info.B)) * 1.2f, 0.0f, 1.0f);

        readonly List<WorldLightSource> characterLightSources = [];

        /// <summary>
        /// Map characters with their 0-based position, visibility and object texture indices (used by the light info cheat).
        /// </summary>
        internal IEnumerable<(uint Index, Position Position, bool Visible, uint[] Textures)> CharacterTextureInfos =>
            mapCharacters.Select(c => (c.Key, c.Value.Position, c.Value.IsVisible, c.Value.TextureIndices.ToArray()));

        /// <summary>
        /// All light sources of the map: lights of map blocks (walls and objects) and of visible map characters.
        /// </summary>
        internal IEnumerable<WorldLightSource> WorldLightSources => StaticLightSources.Concat(CharacterLightSources);

        /// <summary>
        /// Light sources of the visible map characters (they can move, appear and disappear).
        /// </summary>
        internal List<WorldLightSource> CharacterLightSources
        {
            get
            {
                characterLightSources.Clear();

                foreach (var mapCharacter in mapCharacters.Values)
                    mapCharacter.CollectLightSources(characterLightSources);

                return characterLightSources;
            }
        }

        void AddLightSource(uint blockIndex, float x, float y, float z, LightSourceInfo info)
        {
            int seed = (int)(blockIndex * 7919 + (uint)Util.Round(x * 61.0f) + (uint)Util.Round(z * 97.0f) + (uint)Util.Round(y * 13.0f));

            if (!blockLightSources.TryGetValue(blockIndex, out var lights))
                blockLightSources.Add(blockIndex, lights = []);

            lights.Add(new WorldLightSource(x, y, z, info, seed));
            ++StaticLightSourcesVersion;
        }
        readonly Dictionary<uint, MapCharacter> mapCharacters = [];
        static readonly Dictionary<uint, ITextureAtlas> labdataTextures = []; // contains all textures for a labdata (floor, walls, objects and overlays)
        static Graphic[]? labBackgroundGraphics = null;
        public uint CombatBackgroundIndex => labdata?.CombatBackground ?? 0;
        /// <summary>
        /// This contains all block indices that could be changed by map events for labdatas.
        /// </summary>
        static readonly Dictionary<uint, List<uint>> labdataChangeableBlocks = [];
        public Map? Map { get; private set; } = null;
        /// <summary>
        ///  This is the height for the renderer. It is expressed in relation
        ///  to the block size (e.g. wall is 2/3 as height as a block is wide).
        /// </summary>
        float WallHeight => labdata!.WallHeight * Global.DistancePerBlock / BlockSize;
        public event Action<Map>? MapChanged;

        public static void Reset() => MapCharacter.Reset();

        internal bool InteractWithCharacter(uint characterIndex, EventTrigger trigger)
        {
            return mapCharacters.TryGetValue(characterIndex, out var character) && character.Active && character.Interact(trigger, false);
        }

        public CharacterType? CharacterTypeFromBlock(uint x, uint y, out AutomapType automapType)
        {
            automapType = AutomapType.None;
            var character = mapCharacters.Values.FirstOrDefault(c => c.Active && c.Position.X == x && c.Position.Y == y);

            if (character?.Type == CharacterType.MapObject)
            {
                if (character.MapObjectIndex != 0)
                {
                    var mapObject = labdata!.Objects[(int)character.MapObjectIndex - 1];
                    automapType = mapObject.AutomapType;
                }
            }
            else if (character != null)
            {
                automapType = character.Type == CharacterType.Monster ? AutomapType.Monster : AutomapType.Person;
            }

            return character?.Type;
        }

        public bool IsBlockingPlayer(Position position) => IsBlockingPlayer((uint)position.X, (uint)position.Y);

        public bool IsBlockingPlayer(uint x, uint y) => characterBlockingBlocks[0].Contains(x + y * (uint)Map!.Width);

        public RenderMap3D(GameCore game, Map? map, IMapManager mapManager, IGameRenderView renderView, uint playerX, uint playerY, CharacterDirection playerDirection)
        {
            this.game = game;
            camera = renderView.Camera3D;
            this.mapManager = mapManager;
            this.renderView = renderView;

            for (int i = 0; i < characterBlockingBlocks.Length; ++i)
                characterBlockingBlocks[i] = [];

            EnsureLabBackgroundGraphics(renderView.GraphicInfoProvider);

            CreateStars();

            if (map != null)
                SetMap(map, playerX, playerY, playerDirection, game.CurrentPartyMember?.Race ?? Race.Human);

            camera.Turned += CameraTurned;
        }

        void CreateStars()
        {
            stars.ForEach(star => star.Value.Delete());
            stars.Clear();

            var starLayer = renderView!.GetLayer(Layer.Map3DBackground);
            int x = 0;
            var random = new Random();
            int starAreaWidth = StarAreaWidth;
            for (int y = 4; y < 36; ++y)
            {
                x %= starAreaWidth;

                while (x < starAreaWidth)
                {
                    var star = renderView.ColoredRectFactory.Create(1, 1, Color.White, 2);
                    star.X = Global.Map3DViewX + x;
                    star.Y = Global.Map3DViewY + y;
                    star.Layer = starLayer;
                    star.ClipArea = GameCore.Map3DViewArea;
                    star.Visible = false;
                    stars.Add(KeyValuePair.Create(new Position(x, y), star));
                    x += starAreaWidth * 2 / 3 + (int)(random.Next() % (starAreaWidth / 3));
                }
            }
        }

        /// <summary>
        /// The aspect ratio depends on the wall height and the size of the view (immersive mode).
        /// </summary>
        void UpdateAspect()
        {
            if (labdata == null)
                return;

            renderView!.AspectProcessor?.Invoke(ReferenceWallHeight / labdata.WallHeight *
                Global.Map3DViewWidth / Global.Map3DViewHeight);
        }

        /// <summary>
        /// Applies a changed view size (immersive mode) to the sky, floor, ceiling and camera.
        /// The game has to update the sky and light afterwards.
        /// </summary>
        internal void RefreshView()
        {
            if (Map == null || labdata == null)
                return;

            floorColor?.Delete();
            ceilingColor?.Delete();
            horizonSprite?.Destroy();
            horizonSprite = null;
            horizonFog?.Delete();
            horizonFog = null;
            skyColors?.ForEach(c => c?.Delete());
            skyColors = null;

            SetupBackground();
            CreateStars();
            SetFog(Map, labdata);
            UpdateAspect();
            CameraTurned(camera!.Angle);
        }

        void CameraTurned(float angle)
        {
            while (angle <= -360.0f)
                angle += 360.0f;
            while (angle >= 360.0f)
                angle -= 360.0f;

            int scrollX = Util.Round(-SkyScrollWidth * angle / 360.0f);

            if (horizonSprite != null)
                horizonSprite.ScrollTo(scrollX);

            UpdateStars(scrollX);
        }

        void SetupBackground()
        {
            floorColor = renderView!.ColoredRectFactory.Create(Global.Map3DViewWidth + 1, Global.Map3DViewHeight / 2,
                game.GetPaletteColor((byte)Map!.PaletteIndex, labdata!.FloorColorIndex), 0);
            ceilingColor = renderView.ColoredRectFactory.Create(Global.Map3DViewWidth + 1, Global.Map3DViewHeight / 2 + 1,
                game.GetPaletteColor((byte)Map.PaletteIndex, labdata.CeilingColorIndex), 0);
            baseFloorColor = new Color(floorColor.Color);
            baseCeilingColor = new Color(ceilingColor.Color);

            floorColor.X = Global.Map3DViewX;
            floorColor.Y = Global.Map3DViewY + ceilingColor.Height;
            ceilingColor.X = Global.Map3DViewX;
            ceilingColor.Y = Global.Map3DViewY - 1;

            floorColor.Layer = ceilingColor.Layer = renderView.GetLayer(Layer.Map3DBackground);
            floorColor.Visible = ceilingColor.Visible = true;

            if (Map.Flags.HasFlag(MapFlags.Outdoor))
            {
                var clipArea = GameCore.Map3DViewArea.CreateModified(0, 0, 1, 0);
                horizonSprite = new SkySprite(ceilingColor.Height - 20, (x, y) =>
                {
                    var sprite = (renderView.SpriteFactory.Create(144, 20, true, 2) as ILayerSprite)!;
                    sprite.TextureAtlasOffset = HorizonTextureOffset;
                    sprite.ClipArea = clipArea;
                    sprite.PaletteIndex = (byte)(Map.PaletteIndex - 1);
                    sprite.Layer = ceilingColor.Layer;
                    sprite.X = x;
                    sprite.Y = y;
                    return sprite;
                });
                horizonFog = renderView.ColoredRectFactory.Create(Global.Map3DViewWidth, 21, Color.Transparent, 50);
                horizonFog.Layer = renderView.GetLayer(Layer.Map3DBackgroundFog);
                horizonFog.X = Global.Map3DViewX;
                horizonFog.Y = Global.Map3DViewY + ceilingColor.Height - 21;
                horizonFog.Visible = false;
            }
        }

        public void EnableFloorAndCeilingColors(bool enable)
        {
            floorColor!.Visible = ceilingColor!.Visible = enable && game.CanSee();
        }

        void SetColors(PaletteReplacement? paletteReplacement)
        {
            floorColor!.Visible = ceilingColor!.Visible = game.CanSee();

            if (paletteReplacement != null)
            {
                int floorIndex = labdata!.FloorColorIndex * 4;
                byte fr = paletteReplacement.ColorData[floorIndex + 0];
                byte fg = paletteReplacement.ColorData[floorIndex + 1];
                byte fb = paletteReplacement.ColorData[floorIndex + 2];
                int ceilingIndex = labdata.CeilingColorIndex * 4;
                byte cr = paletteReplacement.ColorData[ceilingIndex + 0];
                byte cg = paletteReplacement.ColorData[ceilingIndex + 1];
                byte cb = paletteReplacement.ColorData[ceilingIndex + 2];
                floorColor.Color = new Color(fr, fg, fb);
                ceilingColor.Color = new Color(cr, cg, cb);
                // The realistic lighting needs the base colors to apply the daylight.
                bool realisticLighting = game.CoreConfiguration.RealisticLighting;
                baseFloorColor = realisticLighting ? new Color(floorColor.Color) : null;
                baseCeilingColor = realisticLighting ? new Color(ceilingColor.Color) : null;
            }
            else
            {
                floorColor.Color = game.GetPaletteColor((byte)Map!.PaletteIndex, labdata!.FloorColorIndex);
                ceilingColor.Color = game.GetPaletteColor((byte)Map.PaletteIndex, labdata.CeilingColorIndex);
                baseFloorColor = new Color(floorColor.Color);
                baseCeilingColor = new Color(ceilingColor.Color);
            }
        }

        public void SetMap(Map map, uint playerX, uint playerY, CharacterDirection playerDirection, Race race, bool forceReset = false)
        {
            if (map.Type != MapType.Map3D)
                throw new AmbermoonException(ExceptionScope.Application, "Tried to load a 2D map into a 3D render map.");

            if (forceReset || Map != map)
            {
                Destroy();

                Map = map;
                labdata = mapManager!.GetLabdataForMap(map);                
                EnsureLabdataTextureAtlas();
                EnsureChangeableBlocks();
                UpdateSurfaces();
                SetupBackground();
                CreateStars(); // the star area depends on the view size (immersive mode)
                SetFog(map, labdata);
                AddCharacters();

                SetCameraHeight(race);

                UpdateAspect();

                MapChanged?.Invoke(map);
            }

            camera!.SetPosition(playerX * Global.DistancePerBlock, (map.Height - playerY) * Global.DistancePerBlock);
            camera.TurnTowards((float)playerDirection * 90.0f);
        }

        internal void SetFog(Map map, Labdata labdata, bool lightOff = false)
        {
            Color fogColor;
            float fogDistance;
            bool lightActive = !lightOff && game.CurrentSavegame!.IsSpellActive(ActiveSpellType.Light);

            if (game.CoreConfiguration.ShowFog && game.CanSee())
            {
                if (map.Flags.HasFlag(MapFlags.Sky))
                {
                    byte component;
                    byte alpha;

                    if (game.GameTime!.Hour < 4) // 0-3 (black fog)
                    {
                        alpha = (byte)(game.GameTime.Hour < 3 ? 192 : 192 - game.GameTime.Minute);
                        component = 0;
                        fogDistance = 6;
                    }
                    else if (game.GameTime.Hour < 9) // 4-8 (black to white fog)
                    {
                        alpha = 128;
                        component = (byte)Math.Min(255, (game.GameTime.Hour - 4) * 60 + game.GameTime.Minute);
                        fogDistance = 7;
                    }
                    else if (game.GameTime.Hour < 12) // 9-11 (white to no fog)
                    {
                        alpha = (byte)((12 - game.GameTime.Hour) * 255 / 6);
                        component = 255;
                        fogDistance = game.GameTime.Hour - 1;
                    }
                    else if (game.GameTime.Hour < 17) // 12-16 (no fog)
                    {
                        alpha = 0;
                        component = 0;
                        fogDistance = 10;
                    }
                    else // 17-23 (no to black fog)
                    {
                        int factor = 11;
                        alpha = (byte)((game.GameTime.Hour - 16) * 255 / factor);
                        component = 0;
                        fogDistance = 7;
                    }
                    byte r = Map!.World == World.Morag ? (byte)Math.Min(component * 3 / 2, 255) : component;
                    byte g = Map.World != World.Lyramion ? (byte)Math.Min(component * 3 / 2, 255) : component;
                    fogColor = new Color(r, g, component, alpha);                    
                    if (lightActive && fogDistance < 7.5f)
                        fogDistance += game.CurrentSavegame!.GetActiveSpellLevel(ActiveSpellType.Light) * 2.0f - 1.0f;
                    fogDistance *= Global.DistancePerBlock;
                }
                else if (map.Flags.HasFlag(MapFlags.Indoor))
                {
                    fogColor = new Color(128, 128, 96, 112);
                    fogDistance = Global.DistancePerBlock * 8.0f;
                }
                else
                {
                    fogColor = game.GetPaletteColor((byte)map.PaletteIndex, labdata.CeilingColorIndex).WithFactor(0.25f);
                    fogDistance = Global.DistancePerBlock * (4.5f + game.CurrentSavegame!.GetActiveSpellLevel(ActiveSpellType.Light) * 2.0f);
                }

                if (horizonFog != null)
                {
                    horizonFog.Color = new Color(fogColor, (byte)(Util.Min(fogColor.A / 2, 32 + fogColor.R, 32 + fogColor.G, 32 + fogColor.B)));
                    horizonFog.Visible = fogColor.A != 0;
                }
            }
            else
            {
                fogColor = Color.Transparent;
                fogDistance = 100.0f;
                if (horizonFog != null)
                    horizonFog.Visible = false;
            }

            renderView!.SetFog(fogColor, fogDistance);
        }

        public static float GetFloorY() => -0.25f * ReferenceWallHeight / BlockSize;

        public static float GetLevitatingY() => -0.75f * ReferenceWallHeight / BlockSize;

        public static float GetLevitatingStepSize() => ReferenceWallHeight / (BlockSize * 40.0f);

        /// <summary>
        /// Additional eye height in the immersive mode (in relation to a full wall height).
        /// The wide view makes the party look smaller otherwise.
        /// </summary>
        const float ImmersiveEyeHeight = 0.05f;
        Race? cameraRace = null;

        /// <summary>
        /// Applies the camera height again, e.g. after the immersive mode was toggled.
        /// </summary>
        public void UpdateCameraHeight()
        {
            if (cameraRace != null)
                SetCameraHeight(cameraRace.Value);
        }

        public void SetCameraHeight(Race race)
        {
            cameraRace = race;

            // Race-dependent additional height
            // in relation to a full wall height.
            float add = race switch
            {
                Race.Human => -0.04f,       // Original: 180
                Race.Elf => 0.0f,           // Original: 190
                Race.Dwarf => -0.16f,       // Original: 150
                Race.Gnome => -0.20f,       // Original: 120
                Race.HalfElf => 0.02f,      // Original: 195
                Race.Sylphe => -0.12f,      // Original: 160
                Race.Felinic => 0.0f,       // Original: 190
                Race.Moranian => -0.06f,    // Original: 175
                Race.Thalionic => -0.04f,   // Original: 180
                Race.Animal => -0.30f,      // AA: 100
                Race.Monster => -0.04f,     // AA: 180
                _ => 0.0f
            };

            if (Global.Map3DViewHeight > Global.DefaultMap3DViewHeight)
                add += ImmersiveEyeHeight;

            camera!.GroundY = (-0.5f - add) * ReferenceWallHeight / BlockSize;
            camera.UpdatePosition();
        }

        public void Destroy(bool reset = false)
        {
            floorColor?.Delete();
            ceilingColor?.Delete();
            floor?.Delete();
            ceiling?.Delete();
            horizonSprite?.Destroy();
            horizonFog?.Delete();
            skyColors?.ForEach(c => c?.Delete());
            if (reset)
            {
                stars?.ForEach(s => s.Value?.Delete());
                stars?.Clear();
            }

            floorColor = null;
            ceilingColor = null;
            floor = null;
            ceiling = null;
            horizonSprite = null;
            horizonFog = null;
            skyColors = null;

            walls.Values.ToList().ForEach(walls => walls.ForEach(wall => wall?.Delete()));
            objects.Values.ToList().ForEach(objects => objects.ForEach(obj => obj?.Destroy()));
            mapCharacters.Values.ToList().ForEach(mc => mc?.Destroy());

            walls.Clear();
            objects.Clear();
            blockLightSources.Clear();
            ++StaticLightSourcesVersion;
            ++LightBlockingVersion;
            mapCharacters.Clear();

            blockCollisionBodies.Clear();
            characterBlockingBlocks.ToList().ForEach(b => b.Clear());
            monsterBlockSightBlocks.Clear();
        }

        void EnsureLabBackgroundGraphics(IGraphicInfoProvider graphicInfoProvider)
        {
            labBackgroundGraphics ??= graphicInfoProvider.GetLabBackgroundGraphics().ToArray();
        }

        void EnsureChangeableBlocks()
        {
            if (!labdataChangeableBlocks.ContainsKey(Map!.TilesetOrLabdataIndex))
            {
               var blockIndices = new List<uint>();

                foreach (var mapEvent in Map.Events)
                {
                    if (mapEvent.Type == EventType.ChangeTile)
                    {
                        if (mapEvent is not ChangeTileEvent changeTileEvent)
                            throw new AmbermoonException(ExceptionScope.Data, "Invalid map event.");

                        uint index = Map.PositionToTileIndex(changeTileEvent.X - 1, changeTileEvent.Y - 1);

                        if (!blockIndices.Contains(index))
                            blockIndices.Add(index);
                    }
                }

                labdataChangeableBlocks.Add(Map.TilesetOrLabdataIndex, blockIndices);
            }
        }

        void EnsureLabdataTextureAtlas()
        {
            if (!labdataTextures.ContainsKey(Map!.TilesetOrLabdataIndex))
            {
                var graphics = new Dictionary<uint, Graphic>();

                foreach (var obj in labdata!.Objects)
                {
                    foreach (var subObj in obj.SubObjects)
                    {
                        var graphic = labdata.ObjectGraphics[labdata.ObjectInfos.IndexOf(subObj.Object)];

                        // Note: If the same texture is used multiple times but with different amount of frames
                        // we want to use the graphic with the most frames (highest width) to support all use cases.
                        if (!graphics.TryGetValue(subObj.Object.TextureIndex, out var existingGraphic) || graphic.Width > existingGraphic.Width)
                            graphics[subObj.Object.TextureIndex] = graphic;
                    }
                }
                for (int i = 0; i < labdata.WallGraphics.Count; ++i)
                    graphics.Add((uint)i + 1000u, labdata.WallGraphics[i]);
                if (labdata.FloorGraphic != null)
                    graphics.Add(10000u, labdata.FloorGraphic);
                if (labdata.CeilingGraphic != null)
                    graphics.Add(10001u, labdata.CeilingGraphic);

                graphics.Add(10002u, labBackgroundGraphics![(int)Map.World]);

                labdataTextures.Add(Map.TilesetOrLabdataIndex, TextureAtlasManager.CreateFromGraphics(graphics, 1));
            }

            textureAtlas = labdataTextures[Map.TilesetOrLabdataIndex];
            renderView!.GetLayer(Layer.Map3DBackground).Texture = textureAtlas.Texture;
            renderView.GetLayer(Layer.Map3DCeiling).Texture = textureAtlas.Texture;
            renderView.GetLayer(Layer.Map3D).Texture = textureAtlas.Texture;
            renderView.GetLayer(Layer.Billboards3D).Texture = textureAtlas.Texture;
        }

        Position GetObjectTextureOffset(uint objectIndex)
        {
            return textureAtlas!.GetOffset(objectIndex);
        }

        Position GetWallTextureOffset(uint wallIndex)
        {
            return textureAtlas!.GetOffset(wallIndex + 1000u);
        }

        Position FloorTextureOffset => textureAtlas!.GetOffset(10000u);
        Position CeilingTextureOffset => textureAtlas!.GetOffset(10001u);
        Position HorizonTextureOffset => textureAtlas!.GetOffset(10002u);

        void AddCharacters()
        {
            for (uint characterIndex = 0; characterIndex < Map!.CharacterReferences.Length; ++characterIndex)
            {
                var characterReference = Map.CharacterReferences[characterIndex];

                if (characterReference == null)
                    break;

                AddMapCharacter(renderView!.Surface3DFactory, renderView.GetLayer(Layer.Billboards3D), characterIndex, characterReference);
            }
        }

        public void Pause()
        {
            foreach (var character in mapCharacters)
                character.Value.Pause();
        }

        public void Resume()
        {
            foreach (var character in mapCharacters)
                character.Value.Resume();
        }

        public EventType EventTypeFromBlock(uint x, uint y)
        {
            var block = Map!.Blocks[x, y];

            if (block.MapEventId != 0 && game.CurrentSavegame!.IsEventActive(Map.Index, block.MapEventId - 1))
                return Map.EventList[(int)block.MapEventId - 1].Type;

            return EventType.Invalid;
        }

        public EventType FindEventTypesOnBlock(uint x, uint y, params EventType[] eventTypes)
        {
            if (eventTypes == null || eventTypes.Length == 0)
                return EventType.Invalid;

            var block = Map!.Blocks[x, y];

            if (block.MapEventId == 0 || !game.CurrentSavegame!.IsEventActive(Map.Index, block.MapEventId - 1))
                return EventType.Invalid;
             
            var branches = new Queue<Event>();
            var checkedEvent = new HashSet<Event>();
            var firstEvent = Map.EventList[(int)block.MapEventId - 1];

			EventType CheckEventBranch(Event @event)
            {
                while (@event != null)
                {
                    if (checkedEvent.Contains(@event))
                        break;

                    checkedEvent.Add(@event);

                    if (eventTypes.Contains(@event.Type))
                        return @event.Type;

                    if (@event is ConditionEvent condition)
                    {
                        switch (condition.TypeOfCondition)
                        {
                            case ConditionEvent.ConditionType.Hand:
                            case ConditionEvent.ConditionType.Eye:
                            case ConditionEvent.ConditionType.SayWord:
                            case ConditionEvent.ConditionType.EnterNumber:
                            case ConditionEvent.ConditionType.MultiCursor:
                            case ConditionEvent.ConditionType.Levitating:
                            case ConditionEvent.ConditionType.Mouth:
                            case ConditionEvent.ConditionType.UseItem:
                                // For non-move triggers we don't proceed.
                                return EventType.Invalid;
                            default:
                            {
                                bool lastEventResult = true;
                                var trigger = @event == firstEvent ? EventTrigger.Move : EventTrigger.Always;
                                @event = EventExtensions.ExecuteEvent(@event, Map, game, ref trigger, x, y,
                                    ref lastEventResult, out bool aborted, out _)!;
                                if (aborted)
                                    return EventType.Invalid;
                                break;
                            }
                        }
                    }
                    else
                    {
                        var branch = @event.GetSecondaryBranchSuccessor(Map.Events);

                        if (branch != null && !checkedEvent.Contains(branch))
                            branches.Enqueue(branch);

						@event = @event.Next;
					}                    
                }

                if (branches.Count != 0)
                    return CheckEventBranch(branches.Dequeue());

                return EventType.Invalid;
            }

            return CheckEventBranch(firstEvent);
        }

        public AutomapType AutomapTypeFromBlock(uint x, uint y)
        {
            var characterEventId = mapCharacters.Select(c => c.Value).FirstOrDefault(c => c.Active && c.Position.X == x && c.Position.Y == y)?.EventId ?? 0;

            if (characterEventId != 0)
            {
                var type = Map!.EventAutomapTypes[(int)characterEventId - 1];

                if (type != AutomapType.None)
                    return type;
            }

            var block = Map!.Blocks[x, y];

            if (block.MapEventId != 0 && Map.EventAutomapTypes[(int)block.MapEventId - 1] != AutomapType.None)
            {
                if (game.CurrentSavegame!.IsEventActive(Map.Index, block.MapEventId - 1))
                {
                    var automapType = Map.EventAutomapTypes[(int)block.MapEventId - 1];

                    if (Map.EventList[(int)block.MapEventId - 1] is ChestEvent chestEvent)
                    {
                        if (automapType == AutomapType.Chest && !game.CurrentSavegame.IsChestLocked(chestEvent.RealChestIndex - 1))
                            automapType = AutomapType.ChestOpened;
                    }
                    else if (Map.EventList[(int)block.MapEventId - 1] is DoorEvent doorEvent)
                    {
                        if (automapType == AutomapType.Door && !game.CurrentSavegame.IsDoorLocked(doorEvent.DoorIndex))
                            automapType = AutomapType.DoorOpen;
                    }

                    return automapType;
                }
            }

            if (block.WallIndex != 0)
                return labdata!.Walls[((int)block.WallIndex - 1) % labdata.Walls.Count].AutomapType;
            else if (block.ObjectIndex != 0)
                return labdata!.Objects[((int)block.ObjectIndex - 1) % labdata.Objects.Count].AutomapType;

            return AutomapType.None;
        }

        void GetObjectPosition(Labdata.ObjectPosition objectPosition, float baseX, float baseY, out float x, out float y, out float z,
            bool floorObject, out Size size)
        {
            size = new Size((int)objectPosition.Object.MappedTextureWidth, (int)objectPosition.Object.MappedTextureHeight);
            baseY = -Map!.Height * Global.DistancePerBlock + baseY;
            x = baseX + objectPosition.X * Global.DistancePerBlock / BlockSize;
            z = baseY + Global.DistancePerBlock - Global.DistancePerBlock * objectPosition.Y / BlockSize;

            if (floorObject)
            {
                y = Util.Limit(1, objectPosition.Z, ReferenceWallHeight - 1) * labdata!.WallHeight * Global.DistancePerBlock / (ReferenceWallHeight * BlockSize);
            }
            else
            {
                y = objectPosition.Z + objectPosition.Object.TextureHeight;
                if (y + 0.0001f < ReferenceWallHeight)
                    y = objectPosition.Z + objectPosition.Object.MappedTextureHeight;
                y *= labdata!.WallHeight * Global.DistancePerBlock / (ReferenceWallHeight * BlockSize);
            }
        }

        void UpdateCharacterSurfaceCoordinates(FloatPosition position, ISurface3D surface, Labdata.ObjectPosition objectPosition)
        {
            GetObjectPosition(objectPosition, position.X, position.Y, out float x, out float y, out float z,
                surface.Type == SurfaceType.BillboardFloor, out _);
            surface.X = x;
            surface.Y = y;
            surface.Z = z;
        }

        void UpdateCharacterSurfaceCoordinates(Position position, ISurface3D surface, Labdata.ObjectPosition objectPosition,
            float xOffset = 0.0f, float yOffset = 0.0f)
        {
            GetObjectPosition(objectPosition, position.X * Global.DistancePerBlock, position.Y * Global.DistancePerBlock,
                out float x, out float y, out float z, surface.Type == SurfaceType.BillboardFloor, out _);
            surface.X = x + xOffset;
            surface.Y = y;
            surface.Z = z + yOffset;
        }

        MapCharacter CreateMapCharacter(ISurface3DFactory surfaceFactory, IRenderLayer layer, uint characterIndex,
            Labdata.ObjectPosition objectPosition, Map.CharacterReference characterReference, MapCharacter? parent,
            float extrude)
        {
            float wallHeight = WallHeight;
            var objectInfo = objectPosition.Object;
            bool floorObject = objectInfo.Flags.HasFlag(Tileset.TileFlags.Floor);
            var mapObject = floorObject
                ? surfaceFactory.Create(SurfaceType.BillboardFloor,
                    Global.DistancePerBlock * objectInfo.MappedTextureWidth / BlockSize,
                    Global.DistancePerBlock * objectInfo.MappedTextureHeight / BlockSize,
                    objectInfo.TextureWidth, objectInfo.TextureHeight, objectInfo.TextureWidth,
                    objectInfo.TextureHeight, true, Math.Max(1, (int)objectInfo.NumAnimationFrames),
                    0.7075f * Global.DistancePerBlock) // This ensures drawing over the surrounding floor. It is a bit higher than half the diagonal -> sqrt(2) / 2.
                : surfaceFactory.Create(SurfaceType.Billboard,
                    Global.DistancePerBlock * objectInfo.MappedTextureWidth / BlockSize,
                    wallHeight * objectInfo.MappedTextureHeight / ReferenceWallHeight,
                    objectInfo.TextureWidth, objectInfo.TextureHeight, objectInfo.TextureWidth,
                    objectInfo.TextureHeight, true, Math.Max(1, (int)objectInfo.NumAnimationFrames),
                    extrude);
            mapObject.Layer = layer;
            mapObject.PaletteIndex = (byte)(Map!.PaletteIndex - 1);
            var initialPosition = new Position(characterReference.Positions[0]);
            initialPosition.Offset(-1, -1);
            UpdateCharacterSurfaceCoordinates(initialPosition, mapObject, objectPosition);
            mapObject.TextureAtlasOffset = GetObjectTextureOffset(objectInfo.TextureIndex);
            if (LightSources.TryGetObject3DLight(objectInfo.TextureIndex, out var characterLight))
                mapObject.Emissive = EmissiveFor(characterLight);
            var mapCharacter = new MapCharacter(game, this, mapObject, characterIndex, characterReference,
                objectPosition, objectInfo.TextureIndex, parent, objectInfo.Flags.HasFlag(Tileset.TileFlags.WaveAnimation),
				objectInfo.Flags.HasFlag(Tileset.TileFlags.No3DAnimation), objectInfo.NumAnimationFrames, 8.0f);
            mapCharacter.Active = !game.CurrentSavegame!.GetCharacterBit(Map.Index, characterIndex);
            if (mapCharacter.Active)
                mapObject.Visible = mapCharacter.HasValidPosition;
            return mapCharacter;
        }

        void AddMapCharacter(ISurface3DFactory surfaceFactory, IRenderLayer layer, uint characterIndex,
            Map.CharacterReference characterReference)
        {
            float extrude = 8.0f * ExtrudeStep;
            var obj = labdata!.Objects[(int)characterReference.GraphicIndex - 1];
            var subObject = obj.SubObjects[0];
            var mapCharacter = CreateMapCharacter(surfaceFactory, layer, characterIndex, subObject, characterReference, null, extrude);
            for (int i = 1; i < obj.SubObjects.Count; ++i)
            {
                extrude -= ExtrudeStep;
                mapCharacter.AddChild(CreateMapCharacter(surfaceFactory, layer, characterIndex, obj.SubObjects[i], characterReference, mapCharacter, extrude));
            }
            mapCharacters.Add(characterIndex, mapCharacter);
        }

        void AddObject(ISurface3DFactory surfaceFactory, IRenderLayer layer, uint mapX, uint mapY, Labdata.Object obj)
        {
            uint blockIndex = mapX + mapY * (uint)Map!.Width;
            blockCollisionBodies.Add(blockIndex, new List<ICollisionBody>(8));

            float wallHeight = WallHeight;
            float extrude = 8.0f * ExtrudeStep;
            // Several lights of the same texture in one block (e.g. three lightnings) are together as bright as one.
            var sameLightCount = obj.SubObjects.GroupBy(o => o.Object.TextureIndex).ToDictionary(g => g.Key, g => g.Count());

            foreach (var subObject in obj.SubObjects)
            {
                var objectInfo = subObject.Object;
                bool floorObject = objectInfo.Flags.HasFlag(Tileset.TileFlags.Floor);
                GetObjectPosition(subObject, mapX * Global.DistancePerBlock, mapY * Global.DistancePerBlock,
                    out float x, out float y, out float z, floorObject, out Size size);
                var mapObject = floorObject
                    ? surfaceFactory.Create(SurfaceType.BillboardFloor,
                        Global.DistancePerBlock * size.Width / BlockSize,
                        Global.DistancePerBlock * size.Height / BlockSize,
                        objectInfo.TextureWidth, objectInfo.TextureHeight, objectInfo.TextureWidth,
                        objectInfo.TextureHeight, true, Math.Max(1, (int)objectInfo.NumAnimationFrames),
                        extrude)
                    : surfaceFactory.Create(SurfaceType.Billboard,
                        Global.DistancePerBlock * size.Width / BlockSize,
                        wallHeight * size.Height / ReferenceWallHeight,
                        objectInfo.TextureWidth, objectInfo.TextureHeight, objectInfo.TextureWidth,
                        objectInfo.TextureHeight, true, Math.Max(1, (int)objectInfo.NumAnimationFrames),
                        extrude);
                extrude -= ExtrudeStep;
                mapObject.Layer = layer;
                mapObject.PaletteIndex = (byte)(Map.PaletteIndex - 1);
                mapObject.X = x;
                mapObject.Y = y;
                mapObject.Z = z;
                mapObject.TextureAtlasOffset = GetObjectTextureOffset(objectInfo.TextureIndex);
                mapObject.Visible = true;
                objects.SafeAdd(blockIndex, new MapObject(this, mapObject, objectInfo.TextureIndex,
                    objectInfo.Flags.HasFlag(Tileset.TileFlags.WaveAnimation),
                    objectInfo.Flags.HasFlag(Tileset.TileFlags.No3DAnimation),
                    objectInfo.NumAnimationFrames, 8.0f));

                if (LightSources.TryGetObject3DLight(objectInfo.TextureIndex, out var lightSource))
                {
                    mapObject.Emissive = EmissiveFor(lightSource);
                    // Billboards are positioned at their top center, floor billboards at their center.
                    float lightY = floorObject ? y + 0.05f : y - 0.4f * mapObject.Height;
                    int sameLights = sameLightCount[objectInfo.TextureIndex];
                    AddLightSource(blockIndex, x, lightY, z, sameLights > 1 ? lightSource.WithIntensity(lightSource.Intensity / sameLights) : lightSource);
                }

                // Small objects should not block
                if (objectInfo.MappedTextureWidth >= BlockSize / 5)
                {
                    if (AddCollisionBlock(blockIndex, objectInfo.Flags))
                    {
                        blockCollisionBodies[blockIndex].Add(new CollisionSphere3D
                        {
                            CenterX = mapObject.X,
                            CenterZ = -mapObject.Z,
                            Radius = 0.25f * Global.DistancePerBlock * objectInfo.MappedTextureWidth / BlockSize,
                            PlayerCanPass = !characterBlockingBlocks[0].Contains(blockIndex)
                        });
                    }
                }
            }
        }

        bool AddCollisionBlock(uint blockIndex, Tileset.TileFlags flags)
        {
            bool blockAll = flags.HasFlag(Tileset.TileFlags.BlockAllMovement);
            bool blockAny = blockAll;

            for (int i = 0; i < 15; ++i) // 15 possible collision classes
            {
                if (!characterBlockingBlocks[i].Contains(blockIndex))
                {
                    if (blockAll || !flags.HasFlag((Tileset.TileFlags)(1 << (8 + i))))
                    {
                        characterBlockingBlocks[i].Add(blockIndex);
                        blockAny = true;
                    }
                }
            }

            return blockAny;
        }

        void AddWall(ISurface3DFactory surfaceFactory, IRenderLayer layer, uint mapX, uint mapY, uint wallIndex)
        {
            wallIndex %= (uint)labdata!.Walls.Count;

            uint blockIndex = mapX + mapY * (uint)Map!.Width;
            blockCollisionBodies.Add(blockIndex, new List<ICollisionBody>(4));
            float wallHeight = WallHeight;
            var wallTextureOffset = GetWallTextureOffset(wallIndex);
            var wallFlags = labdata.Walls[(int)wallIndex].Flags;
            bool alpha = wallFlags.HasFlag(Tileset.TileFlags.Transparency);

            AddCollisionBlock(blockIndex, wallFlags);

            if (!monsterBlockSightBlocks.Contains(blockIndex) && wallFlags.HasFlag(Tileset.TileFlags.BlockSight))
                monsterBlockSightBlocks.Add(blockIndex);

            // This is used to determine if surrounded tiles should add a wall.
            // Free block means no wall, non-blocking wall or a transparent/removable wall.
            bool IsFreeBlock(uint mapX, uint mapY)
            {
                var block = Map.Blocks[mapX, mapY];

                if (block.MapBorder)
                    return false;

                if (block.WallIndex == 0)
                    return true;

                var wall = labdata.Walls[((int)block.WallIndex - 1) % labdata.Walls.Count];

                return wall.AutomapType != AutomapType.Wall ||
                    wall.Flags.HasFlag(Tileset.TileFlags.Transparency) ||
                    !(wall.Flags.HasFlag(Tileset.TileFlags.BlockAllMovement) || !wall.Flags.HasFlag(Tileset.TileFlags.AllowMovementWalk)) ||
                    labdataChangeableBlocks[Map.TilesetOrLabdataIndex].Contains(Map.PositionToTileIndex(mapX, mapY));
            }

            var wallData = labdata.Walls[(int)wallIndex];
            LightSources.TryGetWall3DLight(wallData.TextureIndex, out var wallLight);
            bool wallEmitsLight = wallLight.Radius > 0.0f;
            bool overlaysEmitLight = wallData.Overlays?.Any(overlay => LightSources.TryGetWallOverlay3DLight(overlay.TextureIndex, out _)) == true;

            void AddWallLightSources(WallOrientation wallOrientation, float x, float z)
            {
                // Offset of the light in front of the wall face
                const float lightDistance = 0.2f * Global.DistancePerBlock;
                // x/z: start of the wall face, (dirX, dirZ): direction along the face,
                // (normalX, normalZ): direction out of the wall into the free block
                var (dirX, dirZ, normalX, normalZ) = wallOrientation switch
                {
                    WallOrientation.Normal => (1.0f, 0.0f, 0.0f, -1.0f),
                    WallOrientation.Rotated90 => (0.0f, 1.0f, 1.0f, 0.0f),
                    WallOrientation.Rotated180 => (-1.0f, 0.0f, 0.0f, 1.0f),
                    _ => (0.0f, -1.0f, -1.0f, 0.0f)
                };

                void Add(float u, float v, LightSourceInfo info)
                {
                    float lightX = x + dirX * u * Global.DistancePerBlock + normalX * lightDistance;
                    float lightZ = z + dirZ * u * Global.DistancePerBlock + normalZ * lightDistance;
                    AddLightSource(blockIndex, lightX, wallHeight * (1.0f - v), lightZ, info);
                }

                if (wallEmitsLight)
                    Add(wallLight.U, wallLight.V, wallLight);

                if (overlaysEmitLight)
                {
                    foreach (var overlay in wallData.Overlays!)
                    {
                        if (LightSources.TryGetWallOverlay3DLight(overlay.TextureIndex, out var overlayLight))
                        {
                            Add((overlay.PositionX + overlayLight.U * overlay.TextureWidth) / TextureWidth,
                                (overlay.PositionY + overlayLight.V * overlay.TextureHeight) / TextureHeight, overlayLight);
                        }
                    }
                }
            }

            void AddSurface(WallOrientation wallOrientation, float x, float z)
            {
                if (wallEmitsLight || overlaysEmitLight)
                    AddWallLightSources(wallOrientation, x, z);

                var wall = surfaceFactory.Create(SurfaceType.Wall, Global.DistancePerBlock, wallHeight,
                    TextureWidth, TextureHeight, TextureWidth, TextureHeight, alpha, 1, 0.0f, wallOrientation,
                    Map.Flags.HasFlag(MapFlags.Outdoor) ? labdata.CeilingColorIndex : 0);
                wall.Layer = layer;
                wall.PaletteIndex = (byte)(Map.PaletteIndex - 1);
                wall.X = x;
                wall.Y = wallHeight;
                wall.Z = z;
                wall.TextureAtlasOffset = wallTextureOffset;
                wall.Visible = true;
                walls.SafeAdd(blockIndex, wall);

                blockCollisionBodies[blockIndex].Add(new CollisionLine3D
                {
                    X = wallOrientation == WallOrientation.Rotated180 ? x - Global.DistancePerBlock : x,
                    Z = -(wallOrientation == WallOrientation.Rotated270 ? z - Global.DistancePerBlock : z),
                    Horizontal = wallOrientation == WallOrientation.Normal || wallOrientation == WallOrientation.Rotated180,
                    Length = Global.DistancePerBlock,
                    PlayerCanPass = !characterBlockingBlocks[0].Contains(blockIndex)
                });
            }

            float baseX = mapX * Global.DistancePerBlock;
            float baseY = (-Map.Height + mapY) * Global.DistancePerBlock;

            // front face
            if (mapY > 0 && IsFreeBlock(mapX, mapY - 1))
                AddSurface(WallOrientation.Normal, baseX, baseY);

            // left face
            if (mapX < Map.Width - 1 && IsFreeBlock(mapX + 1, mapY))
                AddSurface(WallOrientation.Rotated90, baseX + Global.DistancePerBlock, baseY);

            // back face
            if (mapY < Map.Height - 1 && IsFreeBlock(mapX, mapY + 1))
                AddSurface(WallOrientation.Rotated180, baseX + Global.DistancePerBlock, baseY + Global.DistancePerBlock);

            // right face
            if (mapX > 0 && IsFreeBlock(mapX - 1, mapY))
                AddSurface(WallOrientation.Rotated270, baseX, baseY + Global.DistancePerBlock);
        }

        internal void UpdateBlock(uint x, uint y)
        {
            uint index = x + y * (uint)Map!.Width;
            bool wallRemoved = false;
            ++LightBlockingVersion;

            if (walls.TryGetValue(index, out List<ISurface3D>? value))
            {
                value.ForEach(wall => wall?.Delete());
                walls.Remove(index);
                wallRemoved = true;
            }

            if (objects.TryGetValue(index, out List<MapObject>? value1))
            {
                value1.ForEach(obj => obj?.Destroy());
                objects.Remove(index);
            }

            if (blockLightSources.Remove(index))
                ++StaticLightSourcesVersion;

            blockCollisionBodies.Remove(index);

            for (int i = 0; i < characterBlockingBlocks.Length; ++i)
            {
                if (characterBlockingBlocks[i].Contains(index))
                    characterBlockingBlocks[i].Remove(index);
            }

            monsterBlockSightBlocks.Remove(index);

            var surfaceFactory = renderView!.Surface3DFactory;
            var layer = renderView.GetLayer(Layer.Map3D);
            var billboardLayer = renderView.GetLayer(Layer.Billboards3D);
            var block = Map.Blocks[x, y];

            if (block.WallIndex != 0)
                AddWall(surfaceFactory, layer, x, y, block.WallIndex - 1);
            else if (block.ObjectIndex != 0)
                AddObject(surfaceFactory, billboardLayer, x, y, labdata!.Objects[((int)block.ObjectIndex - 1) % labdata.Objects.Count]);

            if (wallRemoved && (block.WallIndex == 0 || labdata!.Walls[(int)block.WallIndex - 1].Flags.HasFlag(Tileset.TileFlags.Transparency)))
            {
                // Totally removed a wall -> check if adjacent walls need some surfaces.
                for (int testY = -1; testY <= 1; ++testY)
                {
                    int blockY = (int)y + testY;

                    if (blockY < 0 || blockY >= Map.Height)
                        continue;

                    for (int testX = -1; testX <= 1; ++testX)
                    {
                        int blockX = (int)x + testX;

                        if (blockX < 0 || blockX >= Map.Width)
                            continue;

                        var adjacentBlock = Map.Blocks[(uint)blockX, (uint)blockY];

                        if (adjacentBlock.WallIndex != 0)
                        {
                            // Recreate the adjacent wall
                            uint adjacentIndex = (uint)(blockX + blockY * Map.Width);

                            if (walls.TryGetValue(adjacentIndex, out List<ISurface3D>? value2))
                                value2?.ForEach(wall => wall?.Delete());

                            walls.Remove(adjacentIndex);
                            if (blockLightSources.Remove(adjacentIndex))
                                ++StaticLightSourcesVersion;
                            blockCollisionBodies.Remove(adjacentIndex);

                            for (int i = 0; i < characterBlockingBlocks.Length; ++i)
                            {
                                if (characterBlockingBlocks[i].Contains(adjacentIndex))
                                    characterBlockingBlocks[i].Remove(adjacentIndex);
                            }

                            monsterBlockSightBlocks.Remove(adjacentIndex);
                            AddWall(surfaceFactory, layer, (uint)blockX, (uint)blockY, adjacentBlock.WallIndex - 1);
                        }
                    }
                }
            }
        }

        internal void UpdateFloorAndCeilingVisibility(bool showFloor, bool showCeiling)
        {
            if (floor != null)
                floor.Visible = showFloor;
            if (ceiling != null)
                ceiling.Visible = showCeiling && !Map!.Flags.HasFlag(MapFlags.Sky);
        }

        void UpdateSurfaces()
        {
            // Delete all surfaces
            Destroy();

            var surfaceFactory = renderView!.Surface3DFactory;
            var layer = renderView.GetLayer(Layer.Map3D);
            var billboardLayer = renderView.GetLayer(Layer.Billboards3D);

            // Add floor and ceiling
            if (labdata?.FloorGraphic != null)
            {
                floor = surfaceFactory.Create(SurfaceType.Floor,
                    (Map!.Width + 16) * Global.DistancePerBlock, (Map.Height + 16) * Global.DistancePerBlock,
                    FloorTextureWidth, FloorTextureHeight,
                    (uint)(Map.Width + 16) * FloorTextureWidth, (uint)(Map.Height + 16) * FloorTextureHeight, false);
                floor.PaletteIndex = (byte)(Map.PaletteIndex - 1);
                floor.Layer = renderView.GetLayer(Layer.Map3DCeiling);
                floor.X = -8 * Global.DistancePerBlock;
                floor.Y = 0.0f;
                floor.Z = -(Map.Height + 8) * Global.DistancePerBlock;
                floor.TextureAtlasOffset = FloorTextureOffset;
                floor.Visible = game.CoreConfiguration.ShowFloor;
            }
            if (labdata!.CeilingGraphic != null)
            {
                ceiling = surfaceFactory.Create(SurfaceType.Ceiling,
                    (Map!.Width + 16) * Global.DistancePerBlock, (Map.Height + 16) * Global.DistancePerBlock,
                    FloorTextureWidth, FloorTextureHeight,
                    (uint)(Map.Width + 16) * FloorTextureWidth, (uint)(Map.Height + 16) * FloorTextureHeight, false);
                ceiling.PaletteIndex = (byte)(Map.PaletteIndex - 1);
                ceiling.Layer = renderView.GetLayer(Layer.Map3DCeiling);
                ceiling.X = -8 * Global.DistancePerBlock;
                ceiling.Y = WallHeight;
                ceiling.Z = 8 * Global.DistancePerBlock;
                ceiling.TextureAtlasOffset = CeilingTextureOffset;
                ceiling.Visible = game.CoreConfiguration.ShowCeiling && !Map.Flags.HasFlag(MapFlags.Sky);
            }

            // Add walls and objects
            for (uint y = 0; y < Map!.Height; ++y)
            {
                for (uint x = 0; x < Map.Width; ++x)
                {
                    var block = Map.Blocks[x, y];

                    if (block.WallIndex != 0)
                        AddWall(surfaceFactory, layer, x, y, block.WallIndex - 1);
                    else if (block.ObjectIndex != 0)
                        AddObject(surfaceFactory, billboardLayer, x, y, labdata.Objects[((int)block.ObjectIndex - 1) % labdata.Objects.Count]);
                }
            }
        }

        public void HideSky()
        {
            renderView!.PaletteReplacement = null;
            renderView.HorizonPaletteReplacement = null;
            renderView.SetSkyColorReplacement(null, null);
            stars.ForEach(s => s.Value.Visible = false);
            skyColors?.ForEach(c => c?.Delete());

            SetColors(null);            
        }

        /// <summary>
        /// Used by the realistic lighting to tint the floor and ceiling colors.
        /// </summary>
        public void SetColorLight(float r, float g, float b)
        {
            static Color Apply(Color color, float r, float g, float b) => new
            (
                (byte)Util.Limit(0, Util.Round(color.R * r), 255),
                (byte)Util.Limit(0, Util.Round(color.G * g), 255),
                (byte)Util.Limit(0, Util.Round(color.B * b), 255),
                color.A
            );

            if (baseFloorColor is not null)
                floorColor!.Color = Apply(baseFloorColor, r, g, b);
            if (baseCeilingColor is not null)
                ceilingColor!.Color = Apply(baseCeilingColor, r, g, b);
        }

        public void SetColorLightFactor(float lightFactor)
        {
            if (baseFloorColor is not null)
                floorColor!.Color = baseFloorColor.WithLight(lightFactor);
            if (baseCeilingColor is not null)
                ceilingColor!.Color = baseCeilingColor.WithLight(lightFactor);
        }

        public void UpdateSky(ILightEffectProvider lightEffectProvider, ITime time, uint buffLightIntensity)
        {
            if (Map?.Flags.HasFlag(MapFlags.Outdoor) != true)
            {
                SetColors(null);
                return;
            }

            var skyParts = lightEffectProvider.GetSkyParts(Map, time.Hour, time.Minute);
            // With realistic lighting the daylight is applied by the shaders.
            // So the palette replacement of the full daylight is used.
            bool realisticLighting = game.CoreConfiguration.RealisticLighting;
            var paletteReplacement = realisticLighting
                ? lightEffectProvider.GetLightPaletteReplacement(Map, 12, 0, 0, renderView!.GraphicInfoProvider)
                : lightEffectProvider.GetLightPaletteReplacement(Map, time.Hour, time.Minute,
                buffLightIntensity, renderView!.GraphicInfoProvider);
            var horizonPaletteReplacement = lightEffectProvider.GetLightPaletteReplacement(Map, time.Hour, time.Minute,
                0, renderView!.GraphicInfoProvider);

            renderView.PaletteReplacement = paletteReplacement;
            renderView.HorizonPaletteReplacement = horizonPaletteReplacement;

            SetColors(paletteReplacement);

            if (skyParts == null)
            {
                renderView.SetSkyColorReplacement(null, null);
                return;
            }

            skyColors?.ForEach(c => c?.Delete());

            bool canSee = game.CanSee();

            if (canSee)
            {
                // The sky parts are given for the default view height. The immersive view is higher.
                float skyScale = (float)Global.Map3DViewHeight / Global.DefaultMap3DViewHeight;
                skyColors = skyParts.Select(part =>
                {
                    int y = Util.Round(part.Y * skyScale);
                    int height = Math.Max(1, Util.Round((part.Y + part.Height) * skyScale) - y);
                    var skyColor = renderView.ColoredRectFactory.Create(Global.Map3DViewWidth + 1, height, new Color(part.Color), 1);
                    skyColor.X = Global.Map3DViewX;
                    skyColor.Y = Global.Map3DViewY - 1 + y;
                    skyColor.Layer = ceilingColor!.Layer;
                    skyColor.Visible = true;
                    return skyColor;
                }).ToList();
                UpdateStars(Util.Round(-SkyScrollWidth * camera!.Angle / 360.0f));
                renderView.SetSkyColorReplacement(labdata!.CeilingColorIndex, skyColors.Last().Color);
            }
            stars.ForEach(s => s.Value.Visible = canSee && (time.Hour >= 19 || time.Hour < 7));            
        }

        void UpdateStars(int scrollX)
        {
            if (Map == null)
                return;

            int starAreaWidth = StarAreaWidth;
            bool showStars = game.GameTime!.Hour >= 19 || game.GameTime.Hour < 7;
            var starColor = !showStars ? null
                : game.GameTime.Hour < 5 || game.GameTime.Hour >= 21 ? game.GetPaletteColor((int)Map.PaletteIndex, 31)
                : game.GameTime.Hour == 5 || game.GameTime.Hour == 20 ? game.GetPaletteColor((int)Map.PaletteIndex, 30)
                : game.GameTime.Hour == 6 || game.GameTime.Hour == 19 ? game.GetPaletteColor((int)Map.PaletteIndex, 29)
                : null;

            stars.ForEach(s =>
            {
                s.Value.X = s.Key.X + scrollX;

                if (s.Value.X < Global.Map3DViewX - (starAreaWidth - Global.Map3DViewWidth))
                    s.Value.X += starAreaWidth;
                else if (s.Value.X >= Global.Map3DViewX + (starAreaWidth - Global.Map3DViewWidth))
                    s.Value.X -= starAreaWidth;

                if (starColor is not null)
                    s.Value.Color = starColor;
            });
        }

        public void Update(uint ticks, ITime gameTime)
        {
            foreach (var mapObject in objects)
                mapObject.Value.ForEach(obj => obj.Update(ticks));

            if (mapCharacters.Any(c => c.Value.Active))
            {
                var camera = (game.RenderPlayer as Player3D)!.Camera;
                Geometry.Geometry.CameraToMapPosition(Map!, camera.X, camera.Z, out float mapX, out float mapY);
                var playerPosition = new FloatPosition(mapX - 0.5f * Global.DistancePerBlock, mapY - 0.5f * Global.DistancePerBlock);

                foreach (var mapCharacter in mapCharacters.Values)
                    mapCharacter.Update(ticks, gameTime, playerPosition);
            }
        }

        public void UpdateCharacterVisibility(uint characterIndex)
        {
            if (Map!.CharacterReferences[characterIndex] == null)
                throw new AmbermoonException(ExceptionScope.Application, "Null map character");

            bool wasActive = mapCharacters[characterIndex].Active;

            mapCharacters[characterIndex].Active = !game.CurrentSavegame!.GetCharacterBit(Map.Index, characterIndex);

            if (!wasActive && mapCharacters[characterIndex].Active) // avoid instant movement when spawning characters
                mapCharacters[characterIndex].ResetMovementTimer();
        }

        public CollisionDetectionInfo3D GetCollisionDetectionInfoForPlayer(Position position)
        {
            var info = new CollisionDetectionInfo3D();

            for (int y = Math.Max(0, position.Y - 1); y <= Math.Min(Map!.Height - 1, position.Y + 1); ++y)
            {
                for (int x = Math.Max(0, position.X - 1); x <= Math.Min(Map.Width - 1, position.X + 1); ++x)
                {
                    uint blockIndex = (uint)(x + y * Map.Width);

                    if (characterBlockingBlocks[0].Contains(blockIndex) && blockCollisionBodies.ContainsKey(blockIndex))
                    {
                        foreach (var collisionBody in blockCollisionBodies[blockIndex])
                            info.CollisionBodies.Add(collisionBody);
                    }
                }
            }

            return info;
        }

        public bool EventBlocksCharacter(Position position)
        {
            var eventId = Map!.Blocks[position.X, position.Y].MapEventId;

            if (eventId != 0 && game.CurrentSavegame!.IsEventActive(Map.Index, eventId - 1))
            {
                var @event = Map.EventList[(int)eventId - 1];

                switch (@event.Type)
                {
                    case EventType.Door:
                    case EventType.EnterPlace:
                    case EventType.Riddlemouth:
                    case EventType.Teleport:
                        return true;
                }
            }

            return false;
        }

        public CollisionDetectionInfo3D GetCollisionDetectionInfoForMonsterFromPositions(int collisionClass, params Position[] positions)
        {
            var info = new CollisionDetectionInfo3D();

            foreach (var position in positions)
            {
                uint blockIndex = (uint)(position.X + position.Y * Map!.Width);

                if (characterBlockingBlocks[collisionClass].Contains(blockIndex) && blockCollisionBodies.ContainsKey(blockIndex))
                {
                    foreach (var collisionBody in blockCollisionBodies[blockIndex])
                        info.CollisionBodies.Add(collisionBody);

                    if (EventBlocksCharacter(position))
                    {
                        float x = position.X * Global.DistancePerBlock + 0.5f * BlockSize;
                        float z = position.Y * Global.DistancePerBlock + Global.DistancePerBlock - 0.5f * BlockSize;
                        info.CollisionBodies.Add(new CollisionSphere3D
                        {
                            CenterX = x,
                            CenterZ = -z,
                            Radius = 0.5f * BlockSize,
                            PlayerCanPass = false
                        });
                        break;
                    }
                }
                // TODO: characters on tiles
                /*else
                {
                    foreach (var mapCharacter in mapCharacters.Where(c => c.Value?.Active == true && c.Value.Position == position))
                    {
                        var flags = mapCharacter.Value.TileFlags;

                        if (!flags.HasFlag(Tileset.TileFlags.UseBackgroundTileFlags))
                        {
                            var tile = new Tileset.Tile { Flags = flags };

                            if (tile.Flags.HasFlag(Tileset.TileFlags.BlockAllMovement))
                                info.CollisionBodies.Add(mapCharacter.Value.GetCollisionBody());
                        }
                    }
                }*/
        }

            return info;
        }

        public bool TriggerEvents(GameCore game, EventTrigger trigger,
            uint x, uint y, Savegame savegame)
        {
            // first check for NPC interaction
            if (trigger == EventTrigger.Eye || trigger == EventTrigger.Mouth ||
                trigger == EventTrigger.Hand || trigger >= EventTrigger.Item0)
            {
                foreach (var mapCharacter in mapCharacters)
                {
                    if (mapCharacter.Value.Position.X == x && mapCharacter.Value.Position.Y == y)
                    {
                        if (mapCharacter.Value.Interact(trigger, false))
                            return true;
                    }
                }
            }

            return Map!.TriggerEvents(game, trigger, x, y, savegame, out _);
        }
    }
}
