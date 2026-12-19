using System;
using System.IO;
using System.Linq;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHEvidence(W40KDHOwlScalar<bool> found, W40KDHOwlScalar<bool> hidden, W40KDHOwlScalar<bool>? observed)
    {
        private readonly record struct State(bool Found, bool Hidden, bool? Observed);
        private State _current = new(found.Value, hidden.Value, observed?.Value);
        private State _saved = new(found.Value, hidden.Value, observed?.Value);
        private State Original => new(found.Value, hidden.Value, observed?.Value);

        public bool Found => _current.Found;
        public bool Hidden => _current.Hidden;
        public bool? Observed => _current.Observed;
        public string Status => !Found ? "Not found" : Observed == true ? "Observed" : "Found";
        public bool HasChanges => _current != _saved;
        public bool CanRestore => _current != Original && (CanRemove || (!Found || Original.Found) && (Hidden || !Original.Hidden));
        public bool CanRemove { get; private set; }

        public void CheckDependencies(W40KDHInvestigations investigations, W40KDHCaseCatalogue catalogue, string id)
        {
            CanRemove = investigations.ConclusionsVerified && investigations.Conclusions != null && investigations.Conclusions.All(c =>
                c.Status == "Not made" || (c.Status == "Made" && c.Blueprint.HasValue()
                    && catalogue?.PossibleConclusions(id) is { } links && !links.Contains(c.Blueprint, StringComparer.OrdinalIgnoreCase)
                    && !catalogue.Pairs(c.Blueprint).Any(pair => catalogue.ParentClue(pair.First) == id || catalogue.ParentClue(pair.Second) == id)));
        }

        public void SetFound(bool value)
        {
            if (!value && Found && !CanRemove) {
                throw new InvalidOperationException("A conclusion may depend on this evidence.");
            }
            _current = _current with { Found = value };
        }

        public void SetHidden(bool value)
        {
            if (value && !Hidden && Found && !CanRemove) {
                throw new InvalidOperationException("A conclusion may depend on this evidence.");
            }
            _current = _current with { Hidden = value };
        }

        public void SetObserved(bool value)
        {
            if (!Found || Observed == null) {
                throw new InvalidOperationException("Only a found clue can be marked as observed.");
            }
            _current = _current with { Observed = value };
        }

        public void Restore()
        {
            if (CanRestore) {
                _current = Original;
            }
        }
        public void AcceptChanges() => _saved = _current;

        public void WriteTo(byte[] player)
        {
            Write(found, Found);
            Write(hidden, Hidden);
            if (observed is { } field) {
                Write(field, Observed.Value);
            }

            void Write(W40KDHOwlScalar<bool> slot, bool value)
            {
                if ((uint)slot.Offset >= player.Length || player[slot.Offset] != (slot.Value ? 1 : 0)) {
                    throw new InvalidDataException("The saved evidence differs from the original record.");
                }
                player[slot.Offset] = (byte)(value ? 1 : 0);
            }
        }
    }
}
