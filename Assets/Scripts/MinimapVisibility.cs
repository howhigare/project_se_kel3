using UnityEngine;

public class MinimapVisibility : MonoBehaviour
{
    [Header("Referensi Minimap")]
    [SerializeField] private GameObject mapDisplay;

    private void Start()
    {
        if (mapDisplay != null)
        {
            mapDisplay.SetActive(false);
        }
        else
        {
            Debug.LogWarning("MapDisplay belum dihubungkan pada MinimapVisibility.");
        }
    }

    private void Update()
    {
        // Tekan M untuk menampilkan minimap.
        if (Input.GetKeyDown(KeyCode.M))
        {
            if (mapDisplay != null)
            {
                mapDisplay.SetActive(true);
            }
        }

        // Tekan N untuk menyembunyikan minimap.
        if (Input.GetKeyDown(KeyCode.N))
        {
            if (mapDisplay != null)
            {
                mapDisplay.SetActive(false);
            }
        }
    }
}
