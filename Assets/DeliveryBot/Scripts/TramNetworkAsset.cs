using System.Collections.Generic;
using DeliveryBot.CityImport;
using UnityEngine;

namespace DeliveryBot
{
    /// <summary>The three materials of a tram's look (painted body, roof sheet, plain dark parts). Plain data.</summary>
    [System.Serializable]
    public sealed class TramMaterialSet
    {
        public Material Body;
        public Material Roof;
        public Material Dark;

        /// <summary>True when all three materials are assigned.</summary>
        public bool IsComplete => Body != null && Roof != null && Dark != null;
    }

    /// <summary>
    /// Sits on the root of the generated city prefab (written by the OSM importer) and points at
    /// <c>Generated/tram_network.json</c>. Parses the text once and exposes the routes in map metres, so the
    /// runtime finds the tram network through the prefab without a scene edit.
    /// </summary>
    public sealed class TramNetworkAsset : MonoBehaviour
    {
        [SerializeField] private TextAsset network;
        [SerializeField] private Material tramBody;
        [SerializeField] private Material tramRoof;
        [SerializeField] private Material tramDark;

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

        /// <summary>The tram materials the importer linked (may be incomplete for a prefab imported before they existed).</summary>
        public TramMaterialSet Materials => new TramMaterialSet { Body = tramBody, Roof = tramRoof, Dark = tramDark };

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
