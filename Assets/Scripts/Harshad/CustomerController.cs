using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;


public class CustomerController : MonoBehaviour
{
    [Header("Data assets (drag them into the prefab)")]
    [SerializeField] private CustomerSettings settings;
    [SerializeField] private RecipeDatabase recipeDatabase;

    [Header("UI")]
    [SerializeField] private ThinkingBubble thinkingBubble;

    [Header("VIP look")]
    [Tooltip("Leave empty to use the first MeshRenderer on the customer")]
    [SerializeField] private Renderer bodyRenderer;

    [Tooltip("How the customer reacts when the order timer runs out. SCRUM-274 says Furious.")]
    public CustomerReaction orderTimeoutReaction = CustomerReaction.Furious;
    private MaterialPropertyBlock tintBlock;

    [Header("Order Timer UI")]
    [SerializeField] private OrderTimer orderTimerUI;

    public CustomerType customerType;
    public float moveSpeed = 5f;
    public float timer;

    private BakeryOrder myOrder;
    private NavMeshAgent agent;
    private Transform mySeat;
    private Transform plannedSeat;
    private Vector3 seatApproach;
    private bool seatPathRequested;
    private CustomerVisualPicker visualPicker;
    private CustomerState state;
    private Collider bodyCollider;

    // The name shown on the order board (Harshad, Pravin, ...)
    private string displayName;

    // Names that active customers already use, so two customers do not share one
    private static readonly HashSet<string> namesInUse = new HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNames()
    {
        namesInUse.Clear();
    }

    public string DisplayName
    {
        get { return displayName; }
    }

    // Prevents the arrival bell from playing more than once per customer.
    private bool arrivalBellPlayed;

    // My place in the door line (set by the CustomerManager).
    private Vector3 doorTarget;

  
    private float currentThinkingTime;

    // The ONE food this customer wants.
    private FoodType chosenFood;
  
    private int pendingCoins;
    private int pendingDiamonds;

   
    private float orderTimeLeft;

    // How my order ended: satisfied, disappointed, furious or walked out (SCRUM-274).
    private CustomerReaction reaction = CustomerReaction.None;

    public CustomerReaction Reaction
    {
        get { return reaction; }
    }

    // --------------------------------------------------
    // INFO OTHER SCRIPTS CAN ASK FOR
    // --------------------------------------------------

    public bool IsVIP
    {
        get { return customerType == CustomerType.VIP; }
    }
    // True once the order has really been accepted.
    public bool IsWaitingForFood
    {
        get { return state == CustomerState.WaitingForFood; }
    }

    // True when pressing E on this customer would do something.
    public bool CanInteractWithPlayer
    {
        get
        {
            return state == CustomerState.WaitingForPlayer ||
                   state == CustomerState.Ordering ||
                   state == CustomerState.WaitingForFood;
        }
    }
    public bool IsWaitingAtDoor
    {
        get { return state == CustomerState.WaitingAtDoor; }
    }

    // Read-only info for the Customer Ring (SCRUM-529). Changes nothing.
    public bool IsThinking { get { return state == CustomerState.Thinking; } }
    public bool IsWaitingForPlayer { get { return state == CustomerState.WaitingForPlayer; } }
    public bool IsOrdering { get { return state == CustomerState.Ordering; } }
    public float PatienceSeconds { get { return settings != null ? settings.orderPatience : 0f; } }

    // How many seconds the order timer should run for this customer.
    // Normal and VIP durations come from SO_CustomerSettings.
    public float GetOrderTimerSeconds()
    {
        if (settings == null)
        {
            return 0f;
        }

        return IsVIP ? settings.vipOrderTimer : settings.orderTimer;
    }

    private void Awake()
    {

        bodyCollider = GetComponent<Collider>();
        visualPicker = GetComponent<CustomerVisualPicker>();

        if (settings == null)
        {
            Debug.LogError(
                name + " has no CustomerSettings assigned. " +
                "Drag SO_CustomerSettings into the prefab."
            );
        }

        if (orderTimerUI == null)
        {
            orderTimerUI = GetComponentInChildren<OrderTimer>(true);
        }

        if (orderTimerUI != null)
        {
            orderTimerUI.HideTimer();
        }
    }

    // --------------------------------------------------
    // START CUSTOMER
    // --------------------------------------------------

    public void StartCustomer(CustomerType type)
    {
        agent = GetComponent<NavMeshAgent>();

        customerType = type;

        ResetCustomer();

        ApplyLook();

        // --- VIP COLOR LOGIC ---
        // We need to find the bodyRenderer variable first if it's not at the top.
        // Ensure you have this variable at the top of your class:
        // [SerializeField] private MeshRenderer bodyRenderer;

        if (bodyRenderer != null)
        {
            if (IsVIP)
            {
                // Turn Gold for VIPs!
                bodyRenderer.material.color = new Color(1f, 0.84f, 0.25f);
            }
            else
            {
                // Reset to White for Normal customers
                bodyRenderer.material.color = Color.white;
            }
        }

        // Give this customer a real name. The order board and the Console show it.
        ReleaseName();
        displayName = PickName();
        name = IsVIP ? displayName + " (VIP)" : displayName;

        if (agent != null)
        {
            agent.Warp(transform.position);
        }

        if (CustomerManager.Instance == null)
        {
            Debug.LogError("CustomerManager.Instance was not found.");
            ReturnToPool();
            return;
        }

        // Get in line at the door.
        // The arrival bell does NOT play when the customer spawns.
        if (!CustomerManager.Instance.JoinDoorQueue(this))
        {
            Debug.LogWarning(
                name + ": the door is full. Going back to the pool."
            );

            ReturnToPool();
            return;
        }

        Debug.Log(
            name + " spawned as " + customerType +
            " and is walking to the door."
        );
    }

    // --------------------------------------------------
    // CALLED BY THE CUSTOMER MANAGER
    // --------------------------------------------------

    // This is your place in the door line.
    // Also used when the line moves forward.
    public void SetDoorTarget(Vector3 position)
    {
        if (state != CustomerState.GoingToDoor &&
            state != CustomerState.WaitingAtDoor)
        {
            return;
        }

        doorTarget = position;

        // Forget the old path so the agent walks to the new place.
        if (agent != null)
        {
            agent.ResetPath();
        }

        state = CustomerState.GoingToDoor;
    }

    // A seat at a clear table is free.
    // The customer starts walking towards that table.
    // Choose a walkable position beside the chair. The visual moves onto
    // the chair after arrival, while the agent stays on the NavMesh.
    public bool TryPlanSeat(Transform seat)
    {
        if (seat == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return false;

        BakeryTable table = seat.GetComponentInParent<BakeryTable>();
        if (table == null) return false;

        Vector3 surface = table.GetSeatSurface(seat);
        Vector3 outward = -table.GetSeatFacing(seat);
        Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
        Vector3[] directions = { outward, side, -side, (outward + side).normalized, (outward - side).normalized };
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        NavMeshPath path = new NavMeshPath();
        float floorY = seat.position.y;
        bool foundChair = false;
        foreach (Collider chair in seat.GetComponentsInChildren<Collider>())
        {
            if (!chair.enabled || chair.isTrigger) continue;
            floorY = foundChair ? Mathf.Min(floorY, chair.bounds.min.y) : chair.bounds.min.y;
            foundChair = true;
        }

        foreach (Vector3 direction in directions)
        {
            float clearance = table.GetSeatClearance(seat, surface, direction);
            for (int step = 0; step < 4; step++)
            {
                Vector3 candidate = surface + direction * (clearance + agent.radius + 0.15f + step * 0.5f);
                candidate.y = floorY + 0.05f;
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, filter)) continue;
                Vector3 snap = hit.position - candidate;
                snap.y = 0f;
                if (snap.sqrMagnitude > 0.25f) continue;
                if (Vector3.Dot(hit.position - surface, direction) < clearance + agent.radius * 0.75f) continue;
                if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;

                plannedSeat = seat;
                seatApproach = hit.position;
                return true;
            }
        }

        return false;
    }

    private bool MoveToSeat()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        if (!seatPathRequested)
        {
            seatPathRequested = agent.SetDestination(seatApproach);
            if (!seatPathRequested) AbandonSeat();
            return false;
        }

        if (agent.pathPending) return false;

        Vector3 distance = agent.nextPosition - seatApproach;
        distance.y = 0f;
        float stop = agent.stoppingDistance + 0.05f;
        if (distance.sqrMagnitude <= stop * stop)
        {
            agent.ResetPath();
            return true;
        }

        if (agent.hasPath && agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            agent.ResetPath();
            AbandonSeat();
        }
        else if (!agent.hasPath)
        {
            AbandonSeat();
        }

        return false;
    }

    private void AbandonSeat()
    {
        if (CustomerManager.Instance != null) CustomerManager.Instance.ReleaseSeat(mySeat);
        mySeat = null;
        plannedSeat = null;
        seatPathRequested = false;
        state = CustomerState.Leaving;
    }

    public void GoToSeat(Transform seat)
    {
        mySeat = seat;
        if (plannedSeat != seat && !TryPlanSeat(seat))
        {
            AbandonSeat();
            return;
        }
        seatPathRequested = false;

        if (agent != null)
        {
            agent.ResetPath();
        }

        state = CustomerState.GoingToSeat;

        Debug.Log(name + " leaves the door and starts walking to a seat.");
    }

    // The day ended: customers still at the door walk away.
    // Customers who are already seated or eating are left alone.
    public void LeaveBecauseDayEnded()
    {
        if (state != CustomerState.GoingToDoor &&
            state != CustomerState.WaitingAtDoor)
        {
            return;
        }

        if (agent != null)
        {
            agent.ResetPath();
        }

        state = CustomerState.Leaving;

        Debug.Log(name + " was sent home because the day ended.");
    }

    // --------------------------------------------------
    // CUSTOMER REACTION
    // --------------------------------------------------

    // Shows how the order ended above the customer.
    private void ShowReaction(CustomerReaction newReaction)
    {
        reaction = newReaction;

        if (thinkingBubble == null)
        {
            return;
        }

        switch (newReaction)
        {
            case CustomerReaction.Satisfied:
                thinkingBubble.ShowReaction(
                    "Satisfied!",
                    new Color(0.2f, 0.8f, 0.3f)
                );
                break;

            case CustomerReaction.Disappointed:
                thinkingBubble.ShowReaction(
                    "Disappointed",
                    new Color(1f, 0.6f, 0.1f)
                );
                break;

            case CustomerReaction.Furious:
                thinkingBubble.ShowReaction(
                    "FURIOUS!",
                    new Color(0.9f, 0.15f, 0.15f)
                );
                if (BakeryFX.Instance != null) BakeryFX.Instance.AngryPuff(transform.position);   // NEW
                break;

            case CustomerReaction.WalkedOut:
                thinkingBubble.ShowReaction(
                    "Walked out",
                    new Color(0.6f, 0.6f, 0.6f)
                );
                if (BakeryFX.Instance != null) BakeryFX.Instance.AngryPuff(transform.position);   // NEW
                break;
        }
    }

    // --------------------------------------------------
    // END ORDER UNHAPPY
    // --------------------------------------------------

    // Wrong dish or timer ran out:
    // no coins, and the customer leaves.
    private void EndOrderUnhappy(CustomerReaction badReaction)
    {
        HideOrderTimerUI();

        if (BakeryOrderManager.Instance != null)
        {
            BakeryOrderManager.Instance.RemoveOrder(myOrder);
        }

        myOrder = null;

        ShowReaction(badReaction);

        state = CustomerState.Leaving;

        Debug.Log(
            name + " is " + badReaction +
            ". 0 coins. Leaving."
        );
    }

    // --------------------------------------------------
    // FINISH EATING
    // --------------------------------------------------

    // Done eating: leave a dirty plate on the table,
    // free the chair, and walk out.
    private void FinishEating()
    {
        if (thinkingBubble != null)
        {
            thinkingBubble.Hide();
        }

        // Stop this diner's chewing loop
        if (BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.StopEating(transform);
        }

        if (CustomerManager.Instance != null)
        {
            // The plate stays.
            // The table is NOT clear until the player presses E.
            CustomerManager.Instance.LeaveDirtyPlate(mySeat, pendingCoins, pendingDiamonds);
            pendingCoins = 0;
            pendingDiamonds = 0;

            // The chair itself is free right away.
            CustomerManager.Instance.ReleaseSeat(mySeat);
        }

        mySeat = null;

        state = CustomerState.Leaving;

        Debug.Log(
            name + " finished eating, left a dirty plate and is leaving."
        );
    }

    // --------------------------------------------------
    // UPDATE
    // --------------------------------------------------

    private void Update()
    {
        if (state == CustomerState.Leaving && visualPicker != null) visualPicker.ClearSeated();
        // SCRUM-804: solid while sitting (player can't walk through), trigger while walking (can't drag the player)
        if (bodyCollider != null)
        {
            bool seated = state == CustomerState.Thinking
                       || state == CustomerState.WaitingForPlayer
                       || state == CustomerState.Ordering
                       || state == CustomerState.WaitingForFood
                       || state == CustomerState.Eating;

            bodyCollider.isTrigger = !seated;
        }
        // No settings = setup mistake.
        if (settings == null)
        {
            return;
        }

        switch (state)
        {
            case CustomerState.GoingToDoor:

                // Walk to my place in the door line.
                // Do NOT play the bell here.
                if (MoveTo(doorTarget))
                {
                    state = CustomerState.WaitingAtDoor;
                }

                break;

            case CustomerState.WaitingAtDoor:

                // Door customers wait until a table becomes available.
                // The CustomerManager sends them to a seat when one is free.
                break;

            case CustomerState.GoingToSeat:

                if (mySeat == null)
                {
                    break;
                }

                // Move towards the assigned table.
                bool reachedSeat = MoveToSeat();

                // Play the bell when the customer actually starts moving.
                if (!arrivalBellPlayed &&
                    agent != null &&
                    agent.isOnNavMesh &&
                    agent.velocity.sqrMagnitude > 0.04f)
                {
                    arrivalBellPlayed = true;

                    if (BakeryAudioManager.Instance != null)
                    {
                        BakeryAudioManager.Instance.PlayCustomerArrives();

                        Debug.Log(
                            "Arrival bell: " + name +
                            " is approaching its table."
                        );
                    }
                    else
                    {
                        Debug.LogWarning(
                            "BakeryAudioManager.Instance was not found."
                        );
                    }
                }

                // When the customer reaches the table, begin thinking.
                if (reachedSeat)
                {
                    if (visualPicker != null) visualPicker.SetSeated(mySeat);
                   

                    state = CustomerState.Thinking;
                    timer = 0f;

                    currentThinkingTime = Random.Range(
                        settings.thinkingTimeMin,
                        settings.thinkingTimeMax
                    );

                    CreateMyOrder();

                    if (thinkingBubble != null)
                    {
                        thinkingBubble.Show("Thinking...");
                    }

                    Debug.Log(
                        name + " is sitting and thinking for " +
                        currentThinkingTime + " sec."
                    );
                }

                break;
            case CustomerState.Thinking:

                timer += Time.deltaTime;

                if (timer >= currentThinkingTime)
                {
                    state = CustomerState.WaitingForPlayer;

                    timer = 0f;

                    if (thinkingBubble != null)
                    {
                        thinkingBubble.Show(GetOrderText());
                    }

                    Debug.Log(
                        name + " finished thinking and is waiting for the player."
                    );
                }

                break;

            case CustomerState.WaitingForPlayer:

                // Patience timer:
                // the customer walks out if the order is not taken in time.
                timer += Time.deltaTime;

                if (timer >= settings.orderPatience)
                {
                    ShowReaction(CustomerReaction.WalkedOut);

                    state = CustomerState.Leaving;

                    Debug.Log(
                        name + " ran out of patience and is leaving."
                    );
                }

                break;

            case CustomerState.Ordering:

                // The Accept/Reject screen is open. The patience timer does NOT stop:
                // it runs slower (SO_CustomerSettings > Order Board Slowdown).
                timer += Time.deltaTime / Mathf.Max(1f, settings.orderBoardSlowdown);

                if (timer >= settings.orderPatience)
                {
                    ShowReaction(CustomerReaction.WalkedOut);

                    state = CustomerState.Leaving;

                    Debug.Log(
                        name + " ran out of patience while the order screen was open and is leaving."
                    );
                }

                break;

            case CustomerState.WaitingForFood:

                // My own order timer.
                // Runs out = furious, 0 coins.
                if (orderTimeLeft > 0f)
                {
                    orderTimeLeft -= Time.deltaTime;

                    if (orderTimeLeft <= 0f)
                    {
                        EndOrderUnhappy(orderTimeoutReaction);
                    }
                }

                break;

            case CustomerState.Eating:

                timer += Time.deltaTime;

                if (timer >= settings.eatingTime)
                {
                    FinishEating();
                }

                break;

            case CustomerState.Leaving:

                if (CustomerManager.Instance == null)
                {
                    Debug.LogError("CustomerManager.Instance was not found.");
                    break;
                }

                Transform exit = CustomerManager.Instance.GetExitPoint();

                if (exit == null)
                {
                    Debug.LogError(
                        "CustomerManager has no Exit Point assigned."
                    );
                    break;
                }

                if (MoveTo(exit.position))
                {
                    // mySeat is empty for customers who left from the door.
                    CustomerManager.Instance.ReleaseSeat(mySeat);

                    Debug.Log(name + " reached the exit.");

                    ReturnToPool();
                }

                break;
        }
    }



    // --------------------------------------------------
    // PLAYER INTERACTION
    // --------------------------------------------------

    public void InteractWithPlayer()
    {
        Debug.Log(
            name + " interacted with player. Current state: " + state
        );

        if (state == CustomerState.WaitingForPlayer)
        {
            PlayerTakesOrder();
            return;
        }

        if (state == CustomerState.Ordering)
        {
            if (OrderBoardUI.Instance != null)
            {
                OrderBoardUI.Instance.ShowOrder(this);
            }

            return;
        }

        if (state == CustomerState.WaitingForFood)
        {
            ReceiveFood();
            return;
        }

        Debug.Log(name + " cannot interact right now.");
    }

    // --------------------------------------------------
    // GIVE ORDER
    // --------------------------------------------------

    public bool CanGiveOrder()
    {
        return state == CustomerState.WaitingForPlayer;
    }

    public void PlayerTakesOrder()
    {
        if (!CanGiveOrder())
        {
            return;
        }

        state = CustomerState.Ordering;

        if (OrderBoardUI.Instance != null)
        {
            OrderBoardUI.Instance.ShowOrder(this);
        }
        else
        {
            Debug.LogError("OrderBoardUI.Instance was not found.");
        }

        Debug.Log(name + " is giving the player the order.");
    }

    // --------------------------------------------------
    // ACCEPT ORDER
    // --------------------------------------------------

    public void OrderAccepted()
    {
        if (state != CustomerState.Ordering)
        {
            Debug.Log(
                name + " cannot accept order. Current state: " + state
            );

            return;
        }

        if (BakeryOrderManager.Instance == null)
        {
            Debug.LogError("BakeryOrderManager.Instance was not found.");
            return;
        }

        // Hide the bubble only after we know the order is really accepted.
        if (thinkingBubble != null)
        {
            thinkingBubble.Hide();
        }

        myOrder = BakeryOrderManager.Instance.CreateOrder(this, chosenFood);

        // Start the customer's gameplay timer.
        orderTimeLeft = GetOrderTimerSeconds();

        // Start the visible timer ring with the same duration.
        if (orderTimerUI != null)
        {
            orderTimerUI.StartTimer(orderTimeLeft);
        }
        else
        {
            Debug.LogWarning(
                name + ": No OrderTimer found on the customer prefab."
            );
        }

        state = CustomerState.WaitingForFood;
    }

    // The order panel moved on to another customer without accept or reject.
    // Go back to waiting. The patience timer keeps the time it had.
    public void CancelOrdering()
    {
        if (state == CustomerState.Ordering)
        {
            state = CustomerState.WaitingForPlayer;
        }
    }
    // --------------------------------------------------
    // REJECT ORDER
    // --------------------------------------------------

    public void OrderRejected()
    {
        if (state != CustomerState.Ordering)
        {
            return;
        }

        if (thinkingBubble != null)
        {
            thinkingBubble.Hide();
        }

        state = CustomerState.Leaving;

        HideOrderTimerUI();

        Debug.Log(name + "'s order was rejected.");
    }

    // --------------------------------------------------
    // RECEIVE FOOD
    // --------------------------------------------------

    // Serve the dish and get paid.
    public void ReceiveFood()
    {
        if (state != CustomerState.WaitingForFood)
        {
            return;
        }

        if (settings == null)
        {
            Debug.LogError(name + " has no CustomerSettings assigned.");
            return;
        }

        if (PlayerFoodInventory.Instance == null)
        {
            Debug.LogError("PlayerFoodInventory.Instance was not found.");
            return;
        }

        // Nothing happens if the player is carrying no food.
        if (!PlayerFoodInventory.Instance.IsCarryingFood())
        {
            Debug.Log(
                name + " needs " + chosenFood +
                ", but the player is not carrying any food."
            );

            return;
        }

        // The player carries food, but not the dish that was ordered.
        if (!PlayerFoodInventory.Instance.HasFood(chosenFood))
        {
            if (settings.wrongDishDisappoints)
            {
                ServeWrongDish();
            }
            else
            {
                Debug.Log(
                    name + " needs " + chosenFood +
                    ", but the player is not carrying it."
                );
            }

            return;
        }

        // Look up the reward BEFORE taking the dish.
        RecipeData recipe = null;

        if (recipeDatabase != null)
        {
            recipe = recipeDatabase.GetRecipe(chosenFood);
        }

        if (recipe == null)
        {
            Debug.LogError(
                "No recipe found for " + chosenFood +
                ". Check SO_RecipeDatabase and the Food Type on the recipe asset."
            );

            return;
        }

        if (Wallet.Instance == null)
        {
            Debug.LogError("Wallet.Instance was not found!");
            return;
        }

        bool removed = PlayerFoodInventory.Instance.RemoveFood(chosenFood);

        if (!removed)
        {
            Debug.LogError(
                "Could not remove " + chosenFood + " from player inventory."
            );

            return;
        }

        // Hide the order timer after the food is successfully served.
        HideOrderTimerUI();

        // Play the sound after food is successfully served.
        if (BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.PlayDishServed(transform);
        }

        int coins = recipe.coinReward;

        if (IsVIP)
        {
            coins *= settings.vipCoinMultiplier;
        }

        // SCRUM-382: a satisfied customer may leave a tip (20% of the dish price, not the VIP price)
        int tip = BakeryAppeal.RollTip(settings, recipe.coinReward);

        // SCRUM-754: nothing is paid now. The payout waits for the dirty plate.
        pendingCoins = coins + tip;
        pendingDiamonds = IsVIP ? settings.vipDiamondReward : 0;

        Debug.Log(
            name + " (" + customerType + ") received " +
            chosenFood + ". " + pendingCoins + " coins" +
            (pendingDiamonds > 0 ? " and " + pendingDiamonds + " diamonds" : "") +
            " will be paid when the plate is collected."
        );

        // The order is finished, so stop tracking it.
        if (BakeryOrderManager.Instance != null)
        {
            BakeryOrderManager.Instance.RemoveOrder(myOrder);
        }

        myOrder = null;

        ShowReaction(CustomerReaction.Satisfied);


        state = CustomerState.Eating;

        timer = 0f;

        // Start this diner's chewing loop
        if (BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.StartEating(transform);
        }
    }

    // --------------------------------------------------
    // WRONG DISH
    // --------------------------------------------------

    // The player served a dish that was not ordered.
    // Disappointed, 0 coins, 0 diamonds.
    private void ServeWrongDish()
    {
        List<FoodType> carried =
            PlayerFoodInventory.Instance.GetCarriedFoods();

        FoodType wrongDish = carried[0];

        PlayerFoodInventory.Instance.RemoveFood(wrongDish);

        Debug.Log(
            name + " wanted " + chosenFood + " but got " + wrongDish + "."
        );

        EndOrderUnhappy(CustomerReaction.Disappointed);
    }

    // --------------------------------------------------
    // CREATE ORDER
    // --------------------------------------------------

    // Only choose dishes that have a recipe.
    private void CreateMyOrder()
    {
        FoodType food;

        if (recipeDatabase != null &&
            recipeDatabase.TryGetRandomFood(out food))
        {
            chosenFood = food;
        }
        else
        {
            Debug.LogWarning(
                name + ": no recipes in SO_RecipeDatabase. Defaulting to Bread."
            );

            chosenFood = FoodType.Bread;
        }

        Debug.Log(name + " wants " + chosenFood);
    }

    // --------------------------------------------------
    // GET ORDER TEXT / FOOD
    // --------------------------------------------------

    public string GetOrderText()
    {
        return chosenFood.ToString();
    }

    public FoodType GetChosenFood()
    {
        return chosenFood;
    }

    // --------------------------------------------------
    // NAVIGATION
    // --------------------------------------------------

    private bool MoveTo(Vector3 targetPosition)
    {
        if (agent == null)
        {
            Debug.LogError(name + " does not have a NavMeshAgent.");
            return false;
        }

        if (!agent.isOnNavMesh)
        {
            return false;
        }

        if (!agent.hasPath)
        {
            agent.SetDestination(targetPosition);
        }

        if (!agent.pathPending &&
            agent.remainingDistance <= agent.stoppingDistance)
        {
            agent.ResetPath();
            return true;
        }

        return false;
    }


    // A VIP gets the gold colour. A normal customer keeps the material colour.
    // MaterialPropertyBlock changes the colour of THIS customer only,
    // without making a new material for every customer.
    private void ApplyLook()
    {
        if (bodyRenderer == null)
        {
            bodyRenderer = GetComponentInChildren<MeshRenderer>();
        }

        if (bodyRenderer == null || settings == null)
        {
            return;
        }

        if (!IsVIP)
        {
            bodyRenderer.SetPropertyBlock(null);
            return;
        }

        if (tintBlock == null)
        {
            tintBlock = new MaterialPropertyBlock();
        }

        bodyRenderer.GetPropertyBlock(tintBlock);

        // URP shaders use _BaseColor, the built-in shader uses _Color
        tintBlock.SetColor("_BaseColor", settings.vipColor);
        tintBlock.SetColor("_Color", settings.vipColor);

        bodyRenderer.SetPropertyBlock(tintBlock);
    }


    // Picks a random name from the settings list that nobody else is using
    private string PickName()
    {
        string[] names = settings != null ? settings.customerNames : null;

        if (names == null || names.Length == 0)
        {
            return name;
        }

        List<string> free = new List<string>();

        foreach (string candidate in names)
        {
            if (!string.IsNullOrEmpty(candidate) && !namesInUse.Contains(candidate))
            {
                free.Add(candidate);
            }
        }

        string chosen = free.Count > 0
            ? free[Random.Range(0, free.Count)]
            : names[Random.Range(0, names.Length)];

        namesInUse.Add(chosen);

        return chosen;
    }

    private void ReleaseName()
    {
        if (!string.IsNullOrEmpty(displayName))
        {
            namesInUse.Remove(displayName);
            displayName = null;
        }
    }
    // --------------------------------------------------
    // RESET CUSTOMER
    // --------------------------------------------------

    // --------------------------------------------------
    // RESET CUSTOMER
    // --------------------------------------------------

    private void ResetCustomer()
    {

        if (bodyCollider == null) bodyCollider = GetComponent<Collider>();
        if (bodyCollider != null) bodyCollider.isTrigger = true;

        arrivalBellPlayed = false;

        if (thinkingBubble != null)
        {
            thinkingBubble.Hide();
        }

        mySeat = null;
        plannedSeat = null;
        seatPathRequested = false;
        myOrder = null;
        timer = 0f;
        orderTimeLeft = 0f;
        reaction = CustomerReaction.None;
        chosenFood = FoodType.Bread;
        state = CustomerState.GoingToDoor;

        if (agent == null)
        {
            agent = GetComponent<NavMeshAgent>();
        }

        // --- 🌟 ONLY USE THIS SAFE VERSION 🌟 ---
        if (agent != null && agent.isOnNavMesh && agent.enabled)
        {
            agent.ResetPath();
        }
        else if (agent != null)
        {
            // Fallback: If they spawned off the grid, try to snap them to it immediately
            if (NavMesh.SamplePosition(agent.transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                agent.ResetPath();
                Debug.Log("Customer was warped to the nearest NavMesh.");
            }
            else
            {
                Debug.LogWarning("Customer Agent is NOT on the NavMesh! Check Spawn Point Y position and ensure NavMesh is baked.");
            }
        }
        // ----------------------------------------

        HideOrderTimerUI();
    }

    private void OnDisable()
    {
        // Covers pool return, Destroy, and scene unload during a meal.
        // The audio manager can't know a customer went away unless we tell it.
        if (BakeryAudioManager.Instance != null)
        {
            BakeryAudioManager.Instance.StopEating(transform);
        }
    }

    // --------------------------------------------------
    // RETURN TO POOL
    // --------------------------------------------------

    private void ReturnToPool()
    {
        ReleaseName();

        if (CustomerPool.Instance == null)
        {
            Debug.LogError("CustomerPool.Instance was not found.");
            return;
        }

        CustomerPool.Instance.ReturnCustomer(gameObject, customerType);
    }

    // --------------------------------------------------
    // HIDE ORDER TIMER
    // --------------------------------------------------

    private void HideOrderTimerUI()
    {
        if (orderTimerUI != null)
        {
            orderTimerUI.HideTimer();
        }
    }

    public UnityEngine.Sprite GetOrderIcon()
    {
        // Returns null for now, which tells the bubble to just use text/emojis
        return null;
    }

}