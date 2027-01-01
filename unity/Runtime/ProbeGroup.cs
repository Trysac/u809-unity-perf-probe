using UnityEngine;

namespace Trysac.UnityPerfProbe.Runtime
{
    /// <summary>Marks an object that can be switched off for one run, to estimate what it costs.</summary>
    [DisallowMultipleComponent]
    public sealed class ProbeGroup : MonoBehaviour
    {
        [SerializeField] private string groupName = "";

        /// <summary>Name given to <c>-probe-off</c>.</summary>
        public string GroupName
        {
            get => groupName;
            set => groupName = value;
        }
    }
}
