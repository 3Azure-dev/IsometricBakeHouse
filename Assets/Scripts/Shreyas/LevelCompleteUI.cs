using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections;
using UnityEngine.Rendering;

public class LevelCompleteUI : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TMP_Text ingredientsText;
    [SerializeField] private IngredientData flourIngredient;
    [SerializeField] private WandFire1 wand;
    [SerializeField] private Volume blurVolume; // LevelCompleteBlur

    [Header("Hide while results are showing")]
    [SerializeField] private GameObject[] hideOnComplete; // HUD, IngredientCountsRow, MouldCooldownCanvas, WandCooldownCanvas, DunkAimCanvas, MouldZone_1 to 5

    [SerializeField] private float fadeDuration = 0.5f;
    [SerializeField] private float slowMoScale = 0.25f;
    [SerializeField] private float slowMoTime = 0.6f;

    private void Start()
    {
        panel.SetActive(false);
        if (blurVolume != null) blurVolume.weight = 0f;
    }

    public void ShowLevelComplete()
    {
        Debug.Log("ShowLevelComplete called");

        // Hide gameplay UI and world objects that would show through the panel.
        foreach (GameObject go in hideOnComplete)
            if (go != null) go.SetActive(false);

        panel.SetActive(true);
        if (blurVolume != null) blurVolume.weight = 1f;
        LevelState.IsComplete = true;

        // Stop the wand aiming and firing.
        if (wand != null)
        {
            wand.enabled = false;

            var aim = wand.GetComponent<WandAim>();
            if (aim != null) aim.enabled = false;
        }

        var player = FindAnyObjectByType<PlayerController>();
        if (player != null)
            player.SetInputLocked(true);

        if (Inventory1.Instance != null && ingredientsText != null)
            ingredientsText.text = "Ingredients Collected: " + Inventory1.Instance.GetTotalIngredientCount();
        else
            Debug.LogWarning("Results not set: check Inventory1 and the Ingredients Text slot.", this);

        StartCoroutine(FadeIn());
        StartCoroutine(SlowToFinish());
    }

    private IEnumerator FadeIn()
    {
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        float time = 0f;
        while (time < fadeDuration)
        {
            time += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(0f, 1f, time / fadeDuration);
            yield return null;
        }

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
    }

    private IEnumerator SlowToFinish()
    {
        Debug.Log("SlowToFinish started, timeScale = " + Time.timeScale);

        float start = Time.timeScale;
        float t = 0f;

        while (t < slowMoTime)
        {
            t += Time.unscaledDeltaTime;
            Time.timeScale = Mathf.Lerp(start, slowMoScale, t / slowMoTime);
            yield return null;
        }

        Time.timeScale = slowMoScale;
        Debug.Log("SlowToFinish finished, timeScale = " + Time.timeScale);
    }

    public void BackToBakery()
    {
        StopAllCoroutines();
        Time.timeScale = 1f;
        LevelState.IsComplete = false;
        SceneManager.LoadScene("Bakery");
        if (blurVolume != null) blurVolume.weight = 0f;
    }
}