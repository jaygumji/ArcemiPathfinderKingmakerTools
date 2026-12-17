using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcemi.Models.Warhammer40KRogueTrader
{
    public class W40KRTGameAccessor : IGameAccessor
    {
        public static bool Detect(IGameEditFile file) => file.Player.GetAccessor().HasProperty("StarSystemsState");
        public GameDefinition Definition => GameDefinition.Warhammer40K_RogueTrader;

        public W40KRTGameAccessor(IGameEditFile file)
        {
            var evt = new GameOperationEvents(this);
            _mediator = new W40KRTUnitMediator(this, evt);
            OperationEvents = evt;
            File = file;
            file.Party.GetAccessor().PreserveNestedReferencesOnRemoval();
            Party = new W40KRTGamePartyModel(file.Player, file.Header);
            SharedStash = new W40KRTCargoInventoryModel(file.Player.GetAccessor().Object<RefModel>("CargoState"));
            Characters = new GameModelCollection<IGameUnitModel, UnitEntityModel>(file.Party.UnitEntities, a => new W40KRTGameUnitModel(a, _mediator));
            MainCharacter = Characters.FirstOrDefault(c => c.UniqueId.Eq(MainCharacterId));
            SharedInventory = new W40KRTGameSharedInventoryModel(((W40KRTGameUnitModel)MainCharacter)?.RefInventory);
            Management = new W40KRTGameManagementModel(file.Player);
            State = new W40KRTGameStateModel(file.Player, Characters);
        }

        public string MainCharacterId { get => File.Player.GetAccessor().Value<string>("MainCharacter"); set => File.Player.GetAccessor().Value(value, "MainCharacter"); }

        private readonly W40KRTUnitMediator _mediator;

        public IGameEditFile File { get; }
        public IGamePartyModel Party { get; }
        public IGameUnitModel MainCharacter { get; private set; }
        public IGameModelCollection<IGameUnitModel> Characters { get; }
        public IGameInventoryModel SharedInventory { get; }
        public IGameInventoryModel SharedStash { get; }
        public IGameManagementModel Management { get; }
        public IGameStateModel State { get; }
        public IGameOperationEvents OperationEvents { get; }

        public IGameUnitModel GetOwnerOf(IGameUnitModel unit) => _mediator.ParentOf(unit);

        public void SetMainCharacter(IGameUnitModel unit)
        {
            MainCharacterId = unit.UniqueId;
            MainCharacter = unit;
        }
    }
}
