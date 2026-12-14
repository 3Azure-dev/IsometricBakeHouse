using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class PauseMusicOnPause : MonoBehaviour
{
    private AudioSource music;
    private bool pausedByGame;

    private void Awake()
    {
        music = GetComponent<AudioSource>();
    }

    private void Update()
    {
        bool gamePaused = Time.timeScale == 0f;
        if (gamePaused == pausedByGame) return;   // nothing changed

        pausedByGame = gamePaused;

        if (gamePaused) music.Pause();     // freezes at the current position
        else music.UnPause();              // continues from the same spot
    }
}