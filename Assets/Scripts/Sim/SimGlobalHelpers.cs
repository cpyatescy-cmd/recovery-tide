using System;
using System.Collections.Generic;
using RecoveryTide.Core;

namespace RecoveryTide.Sim
{
    // Phase 5 (R12) project-lookup helpers shared by Economy / SimNational / SimGlobal.
    public partial class RecoverySim
    {
        internal bool ContinentHasProject(int continentId, string key)
        {
            if (continentId < 0 || _state.Continents == null || continentId >= _state.Continents.Count) return false;
            ContinentState ct = _state.Continents[continentId];
            if (ct != null && ct.ProjectsDone != null && ct.ProjectsDone.Contains(key)) return true;
            for (int k = 0; k < Ids.CountriesPerContinent; k++)
            {
                int cid = continentId * Ids.CountriesPerContinent + k;
                if (cid < 0 || cid >= _state.Countries.Count) continue;
                CountryState co = _state.Countries[cid];
                if (co != null && co.ProjectsDone != null && co.ProjectsDone.Contains(key)) return true;
            }
            return false;
        }

        internal bool GlobeHasProject(string key)
        {
            return _state.Globe != null && _state.Globe.ProjectsDone != null && _state.Globe.ProjectsDone.Contains(key);
        }
    }
}
