using UnityEngine;

namespace Core.CassetteSelect
{
    /**
     * Component on each vinyl record in the scene.
     *
     * Holds the record's data and references to its parts, and exposes them
     * through IVinyl so that the selection, inspection and player scripts
     * can work with the record.
     */
    public class CassetteInformation : MonoBehaviour
    {
        /** Data of this record */
        [Header("Cassette Data")] [SerializeField]
        private RecordData data;

        public RecordData GetData() => data;
    }
}