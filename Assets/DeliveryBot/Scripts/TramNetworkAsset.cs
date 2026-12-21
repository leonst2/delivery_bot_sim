using System.Collections.Generic;
using DeliveryBot.CityImport;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>
    /// Sits on the root of the generated city prefab (written by the OSM importer) and points at
    /// <c>Generated/tram_network.json</c>. Parses the text once and exposes the routes in map metres, so the
    /// runtime finds the tram network through the prefab without a scene edit.
    /// </summary>
    public sealed class TramNetworkAsset : MonoBehaviour
    {
        [SerializeField] private TextAsset network;

        private List<TramRoute> m_Routes;

        /// <summary>The routes in file order. Empty when there is no file or it cannot be read.</summary>
        public IReadOnlyList<TramRoute> Routes
        {
            get
            {
                if (m_Routes == null)
                {
                    m_Routes = Parse(network);
                }
                return m_Routes;
            }
        }

        /// <summary>True when the network file is assigned.</summary>
        public bool HasNetwork => network != null;

        private static List<TramRoute> Parse(TextAsset asset)
        {
            if (asset == null)
            {
                return new List<TramRoute>();
            }
            try
            {
                return TramRoute.FromJson(asset.text);
            }
            catch (System.Exception e)
            {
                Debug.LogError("TramNetworkAsset: cannot read " + asset.name + ": " + e.Message);
                return new List<TramRoute>();
            }
        }
    }
}
