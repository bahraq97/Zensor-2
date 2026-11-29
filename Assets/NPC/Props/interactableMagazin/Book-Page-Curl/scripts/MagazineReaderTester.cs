using UnityEngine;
using UnityEngine.InputSystem;

public class MagazineReaderTester : MonoBehaviour
{
    [SerializeField] private MagazineReaderUI reader;

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
        {
            reader.Open();
        }
    }
}