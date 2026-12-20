using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class BakeryAudioManager : MonoBehaviour
{
    public static BakeryAudioManager Instance { get; private set; }

    public enum CookingStation { Stove, Oven, PizzaStone }

    [Header("New Station Cooking Loops (Oven keeps the existing Cooking Start clip)")]
    [SerializeField] private AudioClip stoveLoop;
    [SerializeField] private AudioClip pizzaStoneLoop;
    [Range(0f, 2f)][SerializeField] private float stoveLoopVolume = 0.5f;
    [Range(0f, 2f)][SerializeField] private float pizzaStoneLoopVolume = 0.5f;

    private AudioSource stoveSource, pizzaStoneSource, eatingSource;

    [Header("Main Audio Source (for one-shots)")]
    [SerializeField] private AudioSource audioSource;

    [Header("Cooking Loop Audio Source")]
    [Tooltip("Dedicated source for the looping sizzle sound. Will be created automatically if left empty.")]
    [SerializeField] private AudioSource cookingLoopSource;

    [Header("Bakery Sound Effects")]
    [SerializeField] private AudioClip cookingStart;
    [SerializeField] private AudioClip cookingDone;
    [SerializeField] private AudioClip dishServed;
    [SerializeField] private AudioClip coinsEarned;
    [SerializeField] private AudioClip customerArrives;
    [SerializeField] private AudioClip dirtyPlatePickup;
    [Range(0f, 2f)][SerializeField] private float dirtyPlatePickupVolume = 1f;
    [Range(0.5f, 2f)][SerializeField] private float stovePitch = 1f;
    [Range(0.5f, 2f)][SerializeField] private float pizzaStonePitch = 1f;

    [Header("Individual Volume")]
    [Range(0f, 1f)][SerializeField] private float cookingStartVolume = 0.7f;
    [Range(0f, 1f)][SerializeField] private float cookingDoneVolume = 0.8f;
    [Range(0f, 1f)][SerializeField] private float dishServedVolume = 0.7f;
    [Range(0f, 1f)][SerializeField] private float coinsEarnedVolume = 0.7f;
    [Range(0f, 1f)][SerializeField] private float customerArrivesVolume = 0.7f;

    [Header("Distance fade (Stove, Oven, Pizza Stone)")]
    [Tooltip("Full volume inside this distance (world units)")]
    [FormerlySerializedAs("stoveFullVolumeDistance"), SerializeField] private float fadeFullVolumeDistance = 3f;
    [Tooltip("Silent at this distance and beyond")]
    [FormerlySerializedAs("stoveSilentDistance"), SerializeField] private float fadeSilentDistance = 12f;
    [Tooltip("Leave empty to find the object tagged Player")]
    [SerializeField] private Transform playerTransform;

    [Header("Diner Chewing Loop (one per seated customer)")]
    [SerializeField] private AudioClip chewingLoop;
    [Range(0f, 2f)][SerializeField] private float chewingLoopVolume = 0.5f;

    // One looping source per diner currently eating
    private readonly Dictionary<Transform, AudioSource> dinerSources = new Dictionary<Transform, AudioSource>();
    private readonly Stack<AudioSource> idleSources = new Stack<AudioSource>();
    private readonly List<Transform> destroyedDiners = new List<Transform>();

    private Transform stoveEmitter, ovenEmitter, pizzaStoneEmitter;

    private Wallet subscribedWallet;
    private int lastKnownCoins;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Setup main audio source
        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if (audioSource == null)
        {
            Debug.LogError("BakeryAudioManager requires a main AudioSource.", this);
            enabled = false;
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;

        // Setup dedicated cooking loop source
        if (cookingLoopSource == null)
        {
            cookingLoopSource = gameObject.AddComponent<AudioSource>();
        }
        cookingLoopSource.loop = true;          // CRUCIAL: Makes the sizzle play continuously
        cookingLoopSource.playOnAwake = false;
        cookingLoopSource.spatialBlend = 0f;    // 2D sound

        stoveSource = CreateLoopSource();
        pizzaStoneSource = CreateLoopSource();

        eatingSource = CreateLoopSource();
        eatingSource.loop = false;   // one-shots, not a loop
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // --- COOKING SOUND METHODS ---

    public void PlayCookingStart(CookingStation station = CookingStation.Oven, Transform emitter = null)
    {
        AudioSource src; AudioClip clip; float vol; float pitch;

        switch (station)
        {
            case CookingStation.Stove:
                src = stoveSource; clip = stoveLoop; pitch = stovePitch;
                stoveEmitter = emitter;
                vol = stoveLoopVolume * DistanceFactor(stoveEmitter);
                break;
            case CookingStation.PizzaStone:
                src = pizzaStoneSource; clip = pizzaStoneLoop; pitch = pizzaStonePitch;
                pizzaStoneEmitter = emitter;
                vol = pizzaStoneLoopVolume * DistanceFactor(pizzaStoneEmitter);
                break;
            default: // Oven
                src = cookingLoopSource; clip = cookingStart; pitch = 1f;
                ovenEmitter = emitter;
                vol = cookingStartVolume * DistanceFactor(ovenEmitter);
                break;
        }

        if (src == null || clip == null)
        {
            Debug.LogWarning($"BakeryAudioManager: no cooking loop assigned for {station}.", this);
            return;
        }

        if (src.isPlaying && src.clip == clip) return; // already cooking

        src.clip = clip;
        src.volume = vol;
        src.pitch = pitch;
        src.Play();
    }

    public void StopCookingSound(CookingStation station = CookingStation.Oven)
    {
        AudioSource src;
        switch (station)
        {
            case CookingStation.Stove: src = stoveSource; stoveEmitter = null; break;
            case CookingStation.PizzaStone: src = pizzaStoneSource; pizzaStoneEmitter = null; break;
            default: src = cookingLoopSource; ovenEmitter = null; break;
        }

        if (src != null) src.Stop();
    }

    public void PlayCookingDone()
    {
        // Plays the "ding" as a one-shot so it doesn't get cut off
        PlaySound(cookingDone, cookingDoneVolume);
    }

    // --- OTHER SOUND METHODS (Unchanged) ---

    public void PlayDishServed(Transform diner = null)
    {
        if (dishServed == null)
        {
            Debug.LogWarning("BakeryAudioManager: dishServed clip is not assigned.", this);
            return;
        }

        if (eatingSource != null)
            eatingSource.PlayOneShot(dishServed, dishServedVolume * DistanceFactor(diner));
    }

    public void PlayCoinsEarned()
    {
        PlaySound(coinsEarned, coinsEarnedVolume);
    }

    public void PlayCustomerArrives()
    {
        PlaySound(customerArrives, customerArrivesVolume);
    }

    public void PlayDirtyPlatePickup()
    {
        PlaySound(dirtyPlatePickup, dirtyPlatePickupVolume);
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null)
        {
            Debug.LogWarning("BakeryAudioManager: A sound clip has not been assigned.", this);
            return;
        }

        if (audioSource != null)
        {
            audioSource.PlayOneShot(clip, volume);
        }
    }

    // --- WALLET SUBSCRIPTION (Unchanged) ---

    private void OnEnable() { SubscribeToWallet(); }
    private void Start() { SubscribeToWallet(); }

    private void OnDisable()
    {
        if (subscribedWallet != null)
        {
            subscribedWallet.CoinsChanged -= OnCoinsChanged;
            subscribedWallet = null;
        }
    }

    private void SubscribeToWallet()
    {
        Wallet currentWallet = Wallet.Instance;
        if (currentWallet == subscribedWallet) return;

        if (subscribedWallet != null)
            subscribedWallet.CoinsChanged -= OnCoinsChanged;

        subscribedWallet = currentWallet;

        if (subscribedWallet != null)
        {
            lastKnownCoins = subscribedWallet.Coins;
            subscribedWallet.CoinsChanged += OnCoinsChanged;
        }
    }

    private void OnCoinsChanged(int newBalance)
    {
        if (newBalance > lastKnownCoins)
        {
            PlayCoinsEarned();
        }
        lastKnownCoins = newBalance;
    }

    private AudioSource CreateLoopSource()
    {
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.loop = true;
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.outputAudioMixerGroup = audioSource.outputAudioMixerGroup; // keeps your volume sliders working
        return src;
    }

    // --- DISTANCE FADE ---

    private bool loopsPaused;

    private void Update()
    {
        bool paused = Time.timeScale == 0f;

        if (paused != loopsPaused)
        {
            loopsPaused = paused;
            if (paused) PauseLoops();
            else ResumeLoops();
        }

        if (paused) return; // no distance fading while paused

        FadeLoop(stoveSource, stoveEmitter, stoveLoopVolume);
        FadeLoop(pizzaStoneSource, pizzaStoneEmitter, pizzaStoneLoopVolume);
        FadeLoop(cookingLoopSource, ovenEmitter, cookingStartVolume);
        UpdateDinerSounds();   // <-- new
    }

    private void PauseLoops()
    {
        if (stoveSource != null) stoveSource.Pause();
        if (pizzaStoneSource != null) pizzaStoneSource.Pause();
        if (cookingLoopSource != null) cookingLoopSource.Pause();
        if (eatingSource != null) eatingSource.Pause();

        foreach (var src in dinerSources.Values)
            if (src != null) src.Pause();
    }

    private void ResumeLoops()
    {
        if (stoveSource != null) stoveSource.UnPause();
        if (pizzaStoneSource != null) pizzaStoneSource.UnPause();
        if (cookingLoopSource != null) cookingLoopSource.UnPause();
        if (eatingSource != null) eatingSource.UnPause();

        foreach (var src in dinerSources.Values)
            if (src != null) src.UnPause();
    }

    private void FadeLoop(AudioSource src, Transform emitter, float baseVolume)
    {
        if (src == null || emitter == null || !src.isPlaying) return;
        src.volume = baseVolume * DistanceFactor(emitter);
    }

    private float DistanceFactor(Transform emitter)
    {
        if (emitter == null) return 1f;

        if (playerTransform == null)
        {
            GameObject p = GameObject.FindWithTag("Player");
            if (p == null) return 1f; // no player found: stay at normal volume
            playerTransform = p.transform;
        }

        // flat distance on the floor, ignoring height
        Vector3 a = playerTransform.position;
        Vector3 b = emitter.position;
        a.y = 0f; b.y = 0f;

        float t = Mathf.InverseLerp(fadeFullVolumeDistance, fadeSilentDistance, Vector3.Distance(a, b));
        return 1f - Mathf.SmoothStep(0f, 1f, t);
    }

    // --- DINER CHEWING (distance-faded, one source per diner) ---

    public void StartEating(Transform diner)
    {
        if (diner == null) return;

        if (chewingLoop == null)
        {
            Debug.LogWarning("BakeryAudioManager: chewingLoop clip is not assigned.", this);
            return;
        }

        if (!dinerSources.TryGetValue(diner, out AudioSource src))
        {
            src = idleSources.Count > 0 ? idleSources.Pop() : CreateLoopSource();
            dinerSources.Add(diner, src);
        }

        if (src.isPlaying && src.clip == chewingLoop) return;

        src.clip = chewingLoop;
        src.volume = chewingLoopVolume * DistanceFactor(diner);
        src.Play();

        // If the game is paused right now, don't let this start audibly
        if (loopsPaused) src.Pause();
    }

    public void StopEating(Transform diner)
    {
        if (diner == null) return;
        ReleaseDiner(diner);
    }

    private void ReleaseDiner(Transform diner)
    {
        if (!dinerSources.TryGetValue(diner, out AudioSource src)) return;

        dinerSources.Remove(diner);
        if (src != null)
        {
            src.Stop();
            src.clip = null;
            idleSources.Push(src);
        }
    }

    private void UpdateDinerSounds()
    {
        destroyedDiners.Clear();

        foreach (var kv in dinerSources)
        {
            if (kv.Key == null)
                destroyedDiners.Add(kv.Key);   // customer was destroyed mid-meal
            else
                FadeLoop(kv.Value, kv.Key, chewingLoopVolume);
        }

        foreach (var d in destroyedDiners)
            ReleaseDiner(d);
    }
}