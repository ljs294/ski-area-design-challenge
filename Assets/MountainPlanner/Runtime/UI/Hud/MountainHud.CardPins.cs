using System;
using System.Collections.Generic;
using MountainPlanner.UI.Hud;
using MountainPlanner.UI.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// Bug Bash 2 BB111 (owner 2026-12-15): one card at a time, unless a card is pinned. Opening a card closes every
    /// card that isn't pinned. A trail's or lift's card has a Pin button: a pinned card stays open on its trail or lift,
    /// beside the right-hand column, while other cards open and close; a click on another trail then opens a second card.
    /// A pinned card closes with its own ✕, with Esc while the pointer is on it, when it is unpinned and another card
    /// opens, and when its trail or lift is removed.
    /// <para>The trail and lift cards were written as one card each. They are several now: everything one card owns sits
    /// in a slot (<see cref="TrailCardSlot"/>, <see cref="LiftCardSlot"/>), and the card code works on the slot in hand
    /// (<c>_tc</c>, <c>_lc</c>) through the properties below, which carry the old fields' names. The slot in hand is the
    /// card last opened or touched (a press, a key or the focus anywhere in a card puts it in hand before the card's own
    /// handler runs), and it is always an open card while one of its kind is open. Whatever redraws from data
    /// (<see cref="FillTrailCard"/>, <see cref="FillLiftCard"/>) goes over every open card and puts the slot in hand
    /// back.</para>
    /// </summary>
    public sealed partial class MountainHud
    {
        abstract class CardSlot
        {
            public VisualElement Root;
            public Button Pin;
            public bool Pinned;
            public abstract ulong ShownId { get; }
            public bool Open => ShownId != 0;
        }

        sealed class TrailCardSlot : CardSlot
        {
            public ulong Id;
            public Label Name, Symbol, Kind, SwitchHint, MoreText, MoreCaret, GroomLine, SnowLine, SnowReset;
            public VisualElement Kv, SnowKv, Switch, Groom, Snowmaking;
            public KvRows Rows, SnowRows;
            public string SwitchSig, GroomSig, SnowSig;
            /// <summary>A control on the card is out of date and one of its menus is open: it is built when the menu closes (BB110).</summary>
            public bool Held;
            /// <summary>
            /// Owner 2026-11-23: the card opens short (Posted, Length, Vertical, Status, Conditions and the switch); More details
            /// unfolds the rest (the grade, the snow and grass, grooming). It stays as the player left it for the next trail;
            /// a new card starts as the card in hand is.
            /// </summary>
            public bool MoreOpen;
            public Button More;
            public TextField Field;
            public readonly List<ToolDropdown> GroomMenus = new List<ToolDropdown>(), SnowMenus = new List<ToolDropdown>();
            public ToolDropdown PushMenu;   // the card's Push menu (captures open it)
            public override ulong ShownId => Id;
        }

        sealed class LiftCardSlot : CardSlot
        {
            public ulong Id;
            public Label Name, Kind, Plate;
            public string PlateValue = "", SchedSig;
            public VisualElement Kv, Sched;
            public KvRows Rows;
            public Button Ride;
            public TextField Field, PlateField;
            public override ulong ShownId => Id;
        }

        // ---------- the trail card in hand, under the names its code was written with ----------

        TrailCardSlot _tc = new TrailCardSlot();
        readonly List<TrailCardSlot> _trailCards = new List<TrailCardSlot>();

        VisualElement _trailCard { get => _tc.Root; set => _tc.Root = value; }
        ulong _trailCardId { get => _tc.Id; set => _tc.Id = value; }
        Label _trailCardName { get => _tc.Name; set => _tc.Name = value; }
        Label _trailCardSymbol { get => _tc.Symbol; set => _tc.Symbol = value; }
        Label _trailCardKind { get => _tc.Kind; set => _tc.Kind = value; }
        VisualElement _trailCardKv { get => _tc.Kv; set => _tc.Kv = value; }
        KvRows _trailCardRows { get => _tc.Rows; set => _tc.Rows = value; }
        KvRows _trailCardSnowRows { get => _tc.SnowRows; set => _tc.SnowRows = value; }
        string _trailCardSwitchSig { get => _tc.SwitchSig; set => _tc.SwitchSig = value; }
        Label _trailCardSwitchHint { get => _tc.SwitchHint; set => _tc.SwitchHint = value; }
        bool _trailCardHeld { get => _tc.Held; set => _tc.Held = value; }
        VisualElement _trailCardSnowKv { get => _tc.SnowKv; set => _tc.SnowKv = value; }
        VisualElement _trailCardSwitch { get => _tc.Switch; set => _tc.Switch = value; }
        Button _trailCardMore { get => _tc.More; set => _tc.More = value; }
        Label _trailCardMoreText { get => _tc.MoreText; set => _tc.MoreText = value; }
        Label _trailCardMoreCaret { get => _tc.MoreCaret; set => _tc.MoreCaret = value; }
        bool _trailCardMoreOpen { get => _tc.MoreOpen; set => _tc.MoreOpen = value; }
        TextField _trailCardField { get => _tc.Field; set => _tc.Field = value; }
        VisualElement _trailCardGroom { get => _tc.Groom; set => _tc.Groom = value; }
        string _trailCardGroomSig { get => _tc.GroomSig; set => _tc.GroomSig = value; }
        Label _trailCardGroomLine { get => _tc.GroomLine; set => _tc.GroomLine = value; }
        List<ToolDropdown> _trailCardGroomMenus => _tc.GroomMenus;
        ToolDropdown _trailCardPushMenu { get => _tc.PushMenu; set => _tc.PushMenu = value; }
        VisualElement _trailCardSnowmaking { get => _tc.Snowmaking; set => _tc.Snowmaking = value; }
        List<ToolDropdown> _trailCardSnowMenus => _tc.SnowMenus;
        string _trailCardSnowSig { get => _tc.SnowSig; set => _tc.SnowSig = value; }
        Label _trailCardSnowLine { get => _tc.SnowLine; set => _tc.SnowLine = value; }
        Label _trailCardSnowReset { get => _tc.SnowReset; set => _tc.SnowReset = value; }

        // ---------- the lift card in hand ----------

        LiftCardSlot _lc = new LiftCardSlot();
        readonly List<LiftCardSlot> _liftCards = new List<LiftCardSlot>();

        VisualElement _liftCard { get => _lc.Root; set => _lc.Root = value; }
        ulong _liftCardId { get => _lc.Id; set => _lc.Id = value; }
        Label _liftCardName { get => _lc.Name; set => _lc.Name = value; }
        Label _liftCardKind { get => _lc.Kind; set => _lc.Kind = value; }
        Label _liftCardPlate { get => _lc.Plate; set => _lc.Plate = value; }
        string _liftCardPlateValue { get => _lc.PlateValue; set => _lc.PlateValue = value; }
        VisualElement _liftCardKv { get => _lc.Kv; set => _lc.Kv = value; }
        VisualElement _liftCardSched { get => _lc.Sched; set => _lc.Sched = value; }
        KvRows _liftCardRows { get => _lc.Rows; set => _lc.Rows = value; }
        string _liftCardSchedSig { get => _lc.SchedSig; set => _lc.SchedSig = value; }
        Button _liftCardRide { get => _lc.Ride; set => _lc.Ride = value; }
        TextField _liftCardField { get => _lc.Field; set => _lc.Field = value; }
        TextField _liftCardPlateField { get => _lc.PlateField; set => _lc.PlateField = value; }

        // ---------- slots ----------

        /// <summary>Where a card that isn't pinned lives: the right-hand column once the Network tab is wired (NT12), the HUD's layer before.</summary>
        VisualElement _cardHome;
        VisualElement _pinRow;
        CardSlot _cardUnderPointer;

        /// <summary>A new trail card, built as the first was; it is the card in hand when this returns.</summary>
        TrailCardSlot NewTrailSlot()
        {
            var slot = new TrailCardSlot { MoreOpen = _tc.MoreOpen };
            _tc = slot;
            BuildTrailCard();
            _trailCards.Add(slot);
            HomeCard(slot);
            WireCard(slot, () => TakeTrailCard(slot));
            return slot;
        }

        LiftCardSlot NewLiftSlot()
        {
            var slot = new LiftCardSlot();
            _lc = slot;
            BuildLiftCard();
            _liftCards.Add(slot);
            HomeCard(slot);
            WireCard(slot, () => TakeLiftCard(slot));
            return slot;
        }

        void HomeCard(CardSlot slot)
        {
            var home = _cardHome ?? _root.Q("hud");
            slot.Root.EnableInClassList("an-card--stacked", _cardHome != null);
            if (slot.Root.parent != home) home.Add(slot.Root);
        }

        /// <summary>NT12: the cards that aren't pinned stack under the legend in the right-hand column.</summary>
        void HomeCardsIn(VisualElement column)
        {
            _cardHome = column;
            foreach (var s in _trailCards) if (!s.Pinned) HomeCard(s);
            foreach (var s in _liftCards) if (!s.Pinned) HomeCard(s);
        }

        /// <summary>
        /// A press, a key or the focus anywhere in a card puts its slot in hand before the card's own handler runs
        /// (the handlers read the card in hand). The pointer over it is what Esc closes when the card is pinned.
        /// </summary>
        void WireCard(CardSlot slot, Action take)
        {
            var root = slot.Root;
            root.RegisterCallback<PointerDownEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<ClickEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<FocusInEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<FocusOutEvent>(_ => take(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerEnterEvent>(_ => _cardUnderPointer = slot);
            root.RegisterCallback<PointerLeaveEvent>(_ => { if (ReferenceEquals(_cardUnderPointer, slot)) _cardUnderPointer = null; });
        }

        void TakeTrailCard(TrailCardSlot slot)
        {
            if (ReferenceEquals(_tc, slot) || !slot.Open) return;
            _tc = slot;
            _trailsList?.SetFocused(slot.Id);
            TrailFocused?.Invoke(slot.Id);
        }

        void TakeLiftCard(LiftCardSlot slot)
        {
            if (ReferenceEquals(_lc, slot) || !slot.Open) return;
            _lc = slot;
            _liftsList?.SetFocused(slot.Id);
            LiftFocused?.Invoke(slot.Id);
        }

        TrailCardSlot TrailSlotShowing(ulong id)
        {
            foreach (var s in _trailCards) if (s.Open && s.Id == id) return s;
            return null;
        }

        LiftCardSlot LiftSlotShowing(ulong id)
        {
            foreach (var s in _liftCards) if (s.Open && s.Id == id) return s;
            return null;
        }

        /// <summary>The card a new trail opens in: the open card that isn't pinned (it moves to the trail), a closed one, or a new one.</summary>
        TrailCardSlot FreeTrailSlot()
        {
            foreach (var s in _trailCards) if (s.Open && !s.Pinned) return s;
            foreach (var s in _trailCards) if (!s.Open) return s;
            return NewTrailSlot();
        }

        LiftCardSlot FreeLiftSlot()
        {
            foreach (var s in _liftCards) if (s.Open && !s.Pinned) return s;
            foreach (var s in _liftCards) if (!s.Open) return s;
            return NewLiftSlot();
        }

        /// <summary>The card in hand closed: another open card of its kind is in hand (the one that isn't pinned first).</summary>
        void KeepTrailCardInHandOpen()
        {
            if (_tc.Open) return;
            TrailCardSlot next = null;
            foreach (var s in _trailCards) if (s.Open && (next == null || !s.Pinned)) next = s;
            if (next != null) _tc = next;
        }

        void KeepLiftCardInHandOpen()
        {
            if (_lc.Open) return;
            LiftCardSlot next = null;
            foreach (var s in _liftCards) if (s.Open && (next == null || !s.Pinned)) next = s;
            if (next != null) _lc = next;
        }

        /// <summary>
        /// Every open trail card from its trail. Text is set in place; a control (a menu, a switch) is built again only when
        /// what it offers has changed. <paramref name="force"/> false is a live update: it never closes a menu the player
        /// has open, and builds what it held when the menu closes (Bug Bash 2 BB110).
        /// </summary>
        void FillTrailCard(bool force = true)
        {
            var hand = _tc;
            for (int i = 0; i < _trailCards.Count; i++)
            {
                if (!_trailCards[i].Open) continue;
                _tc = _trailCards[i];
                FillOneTrailCard(force);
            }
            _tc = hand;
        }

        /// <summary>Every open lift card from its lift.</summary>
        void FillLiftCard()
        {
            var hand = _lc;
            for (int i = 0; i < _liftCards.Count; i++)
            {
                if (!_liftCards[i].Open) continue;
                _lc = _liftCards[i];
                FillOneLiftCard();
            }
            _lc = hand;
        }

        bool AnyTrailCardHeld
        {
            get { foreach (var s in _trailCards) if (s.Open && s.Held) return true; return false; }
        }

        /// <summary>A menu is open on one of the trail cards (a redraw waits for it to close, BB110).</summary>
        bool TrailCardMenuOpen
        {
            get
            {
                foreach (var s in _trailCards)
                    if (s.GroomMenus.Exists(d => d.Open) || s.SnowMenus.Exists(d => d.Open)) return true;
                return false;
            }
        }

        /// <summary>A trail or lift card that isn't pinned is open: the legend folds for it (pinned cards stand beside the column).</summary>
        bool StackedCardOpen
        {
            get
            {
                foreach (var s in _trailCards) if (s.Open && !s.Pinned) return true;
                foreach (var s in _liftCards) if (s.Open && !s.Pinned) return true;
                return false;
            }
        }

        // ---------- one card at a time ----------

        /// <summary>A card of <paramref name="kind"/> opens: every card of another kind that isn't pinned closes.</summary>
        void CloseUnpinnedCards(string kind)
        {
            if (kind != "trail") CloseTrailCardIfOpen();
            if (kind != "lift") CloseLiftCardIfOpen();
            if (kind != "area") CloseAreaCardIfOpen();
            if (kind != "skier") CloseSkierCardIfOpen();
            if (kind != "water") CloseWaterCardIfOpen();
            if (kind != "groom") CloseGroomCardIfOpen();
        }

        void CloseSlot(CardSlot slot)
        {
            if (ReferenceEquals(_cardUnderPointer, slot)) _cardUnderPointer = null;
            if (slot is TrailCardSlot t) { _tc = t; CloseTrailCard(); }
            else if (slot is LiftCardSlot l) { _lc = l; CloseLiftCard(); }
        }

        /// <summary>The kind and id of the trail or lift card whose closing <see cref="CardClosed"/> tells of (null for any other card).</summary>
        public string ClosedCardKind { get; private set; }
        public ulong ClosedCardId { get; private set; }

        // ---------- the pin ----------

        Button PinButton(CardSlot slot, string name)
        {
            var pin = new Button { name = name, text = "Pin" };
            pin.clicked += () => SetPinned(slot, !slot.Pinned);
            pin.AddToClassList("mp-x");
            pin.AddToClassList("an-card__pin");
            slot.Pin = pin;
            ShowPin(slot);
            return pin;
        }

        static void ShowPin(CardSlot slot)
        {
            if (slot.Pin == null) return;
            slot.Pin.text = slot.Pinned ? "Pinned" : "Pin";
            slot.Pin.tooltip = slot.Pinned ? "Pinned: this card stays open while others open and close. Click to unpin"
                                           : "Pin: keep this card open while you open others";
            slot.Pin.EnableInClassList("an-card__pin--on", slot.Pinned);
            slot.Root?.EnableInClassList("an-card--pinned", slot.Pinned);
        }

        void SetPinned(CardSlot slot, bool on)
        {
            if (slot.Root == null || slot.Pinned == on) return;
            if (!on && slot.Open)
            {
                // One card at a time: unpinned, this is the one card. While the others close it still counts as pinned, so
                // nothing that follows a closing card (the app clears its pick) takes it with them.
                if (slot is TrailCardSlot)
                    foreach (var s in _trailCards.ToArray()) if (s.Open && !s.Pinned) CloseSlot(s);
                if (slot is LiftCardSlot)
                    foreach (var s in _liftCards.ToArray()) if (s.Open && !s.Pinned) CloseSlot(s);
                CloseUnpinnedCards(slot is TrailCardSlot ? "trail" : "lift");
                if (slot is TrailCardSlot t && t.Open) _tc = t;
                if (slot is LiftCardSlot l && l.Open) _lc = l;
            }
            slot.Pinned = on;
            if (on)
            {
                slot.Root.RemoveFromClassList("an-card--stacked");
                PinRow().Add(slot.Root);
            }
            else HomeCard(slot);
            ShowPin(slot);
            FoldLegend();
        }

        /// <summary>The pinned cards' row: left of the right-hand column, the newest furthest left.</summary>
        VisualElement PinRow()
        {
            if (_pinRow != null) return _pinRow;
            _pinRow = new VisualElement { name = "pinned-cards", pickingMode = PickingMode.Ignore };
            _pinRow.AddToClassList("an-pins");
            _root.Q("hud").Add(_pinRow);
            _root.Q("rcol")?.RegisterCallback<GeometryChangedEvent>(_ => PlacePinRow());
            PlacePinRow();
            return _pinRow;
        }

        /// <summary>The row clears the column however wide it is (the legend beside the layers makes it wider).</summary>
        void PlacePinRow()
        {
            if (_pinRow == null) return;
            var rcol = _root.Q("rcol");
            float width = rcol != null && !float.IsNaN(rcol.layout.width) ? rcol.layout.width : 0;
            _pinRow.style.right = Mathf.Max(PinRowRight, 10f + width + 6f);
        }

        /// <summary>The right-hand column's 10 px margin, a card's 300 px and a 6 px gap.</summary>
        const float PinRowRight = 316f;

        /// <summary>Esc with the pointer on a pinned card closes it (true when it did); other cards close as they did.</summary>
        public bool ClosePinnedCardUnderPointer()
        {
            var slot = _cardUnderPointer;
            if (slot == null || !slot.Pinned || !slot.Open) return false;
            CloseSlot(slot);
            return true;
        }

        // ---------- tests and captures ----------

        /// <summary>How many trail cards are open.</summary>
        public int OpenTrailCardCount { get { int n = 0; foreach (var s in _trailCards) if (s.Open) n++; return n; } }
        /// <summary>How many lift cards are open.</summary>
        public int OpenLiftCardCount { get { int n = 0; foreach (var s in _liftCards) if (s.Open) n++; return n; } }
        /// <summary>Whether a card is open on that trail, and whether it is pinned.</summary>
        public bool TrailCardShown(ulong id) => TrailSlotShowing(id) != null;
        public bool TrailCardPinned(ulong id) => TrailSlotShowing(id)?.Pinned ?? false;
        /// <summary>Whether a card is open on that lift, and whether it is pinned.</summary>
        public bool LiftCardShown(ulong id) => LiftSlotShowing(id) != null;
        public bool LiftCardPinned(ulong id) => LiftSlotShowing(id)?.Pinned ?? false;
        /// <summary>The trail (or lift) whose card is in hand: the one last opened or touched (0 for none).</summary>
        public ulong TrailCardInHand => _tc.Id;
        public ulong LiftCardInHand => _lc.Id;

        /// <summary>Clicks the Pin button of the card open on that trail (tests, captures); false when there is no such card.</summary>
        public bool ClickTrailCardPin(ulong id) => ClickPin(TrailSlotShowing(id));
        /// <summary>Clicks the Pin button of the card open on that lift.</summary>
        public bool ClickLiftCardPin(ulong id) => ClickPin(LiftSlotShowing(id));
        /// <summary>Clicks the ✕ of the card open on that trail (tests, captures).</summary>
        public bool ClickTrailCardClose(ulong id) => Click(TrailSlotShowing(id)?.Root.Q<Button>("trail-card-x"));
        public bool ClickLiftCardClose(ulong id) => Click(LiftSlotShowing(id)?.Root.Q<Button>("lift-card-x"));
        /// <summary>The pointer is on the card open on that trail (tests): what Esc closes when it is pinned.</summary>
        public void PointAtTrailCardForTest(ulong id) => _cardUnderPointer = TrailSlotShowing(id);

        static bool ClickPin(CardSlot slot) => Click(slot?.Pin);

        static bool Click(Button b)
        {
            if (b == null) return false;
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
            return true;
        }
    }
}
