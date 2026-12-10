using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;



public class MagazineReaderUI : MonoBehaviour
{
    [SerializeField] private Book book;
    public UnityEvent OnClosed;

    public void Open()
    {
        if (book == null)
        {
            Debug.LogError("MagazineReaderUI: Book fehlt", this);
            return;
        }
        
        gameObject.SetActive(true);
        book.currentPage = 0;
        book.UpdateSprites();
    }

    public void Close()
    {
        if (!gameObject.activeSelf)
        {
            return;
        }

        gameObject.SetActive(false);
        OnClosed?.Invoke();
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Close();
        }
    }
}