using UnityEngine;

public class HatchbackSpawner : MonoBehaviour
{
    [Header("Car Settings")]
    [SerializeField] private GameObject carPrefab;
    [SerializeField] private KeyCode spawnKey = KeyCode.C;
    [SerializeField] private KeyCode stopKey = KeyCode.S;
    [SerializeField] private float speed = 12f;

    [Header("Route (West to East)")]
    [SerializeField] private Vector3 spawnPosition = new Vector3(-82.5f, 0.1f, -2.1f);
    [SerializeField] private Vector3 spawnEulerAngles = new Vector3(0f, 90f, 0f);
    [SerializeField] private float despawnX = 82.5f;

    [Header("Zebra Cross Stop")]
    [SerializeField] private Transform zebraCross;
    [SerializeField] private float fallbackZebraMinX = -8.49f;
    [SerializeField] private float stopMarginBeforeZebra = 0.5f;

    private GameObject activeCar;
    private float stopX;

    private void Update()
    {
        if (activeCar == null)
        {
            if (Input.GetKeyDown(spawnKey) && carPrefab != null)
            {
                activeCar = Instantiate(carPrefab, spawnPosition, Quaternion.Euler(spawnEulerAngles));
                stopX = CalculateStopX(activeCar);
            }
            return;
        }

        float currentX = activeCar.transform.position.x;
        float nextX = currentX + speed * Time.deltaTime;

        // Holding S only matters near the zebra crossing; the car keeps moving while far away.
        // Once it reaches the stop line, it waits there until S is released.
        if (Input.GetKey(stopKey) && currentX <= stopX && nextX >= stopX)
        {
            Vector3 stopPosition = activeCar.transform.position;
            stopPosition.x = stopX;
            activeCar.transform.position = stopPosition;
            return;
        }

        activeCar.transform.position = new Vector3(nextX, activeCar.transform.position.y, activeCar.transform.position.z);

        // Releasing S resumes the car. After crossing stopX, S no longer affects it.
        if (activeCar.transform.position.x >= despawnX)
        {
            Destroy(activeCar);
            activeCar = null;
        }
    }

    private float CalculateStopX(GameObject car)
    {
        float zebraMinX = fallbackZebraMinX;
        if (zebraCross != null)
        {
            Renderer[] zebraRenderers = zebraCross.GetComponentsInChildren<Renderer>();
            if (zebraRenderers.Length > 0)
            {
                Bounds zebraBounds = zebraRenderers[0].bounds;
                for (int i = 1; i < zebraRenderers.Length; i++)
                {
                    zebraBounds.Encapsulate(zebraRenderers[i].bounds);
                }
                zebraMinX = zebraBounds.min.x;
            }
        }

        float carFrontOffset = 2f;
        Renderer[] carRenderers = car.GetComponentsInChildren<Renderer>();
        if (carRenderers.Length > 0)
        {
            Bounds carBounds = carRenderers[0].bounds;
            for (int i = 1; i < carRenderers.Length; i++)
            {
                carBounds.Encapsulate(carRenderers[i].bounds);
            }
            carFrontOffset = carBounds.max.x - car.transform.position.x;
        }

        return zebraMinX - stopMarginBeforeZebra - carFrontOffset;
    }
}
