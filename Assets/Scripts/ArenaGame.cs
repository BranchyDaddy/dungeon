using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// ПОДЗЕМНАЯ АРЕНА: выживание волнами. WASD - ходить, мышь - целиться, ЛКМ - стрелять, Пробел - рывок, Esc - пауза.
// Спрайты и звуки: Double Dot Studios, CC BY 4.0 (https://github.com/DoubleDotStudios)
public class ArenaGame : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { new GameObject("ArenaGame").AddComponent<ArenaGame>(); }

    enum Kind { Blue, Green, Ghost, Rock }
    enum State { Menu, Help, Play, Paused, Upgrade, Over }

    class Enemy { public Kind kind; public Transform tf; public SpriteRenderer sr; public Sprite[] fr; public Vector2 p, kb; public float speed, rad, anim, flash, seed; public int hp, dmg, pts; public bool ghostly; public int shots; public float shotT; }
    class Bullet { public Transform tf; public Vector2 vel; public float life; public int dmg; }
    class Pick { public Transform tf; public float life; }
    class Bit { public Transform tf; public SpriteRenderer sr; public Vector2 vel; public float t, life; }
    class Pop { public string text; public Vector3 pos; public float t; public Color col; }

    const string Path = "WhackDungeon/";
    static readonly string[] HeroNames = { "Боец", "Розочка", "Тень", "Лазурь" };
    static readonly string[] DiffNames = { "Легко", "Нормально", "Тяжело" };
    static readonly int[] DiffHp = { 7, 5, 3 };
    static readonly float[] DiffSpd = { 0.85f, 1f, 1.5f };

    readonly List<Enemy> ens = new List<Enemy>();
    readonly List<Bullet> bullets = new List<Bullet>();
    readonly List<Bullet> eshots = new List<Bullet>();
    readonly List<Pick> picks = new List<Pick>();
    readonly List<Bit> bits = new List<Bit>();
    readonly List<Pop> pops = new List<Pop>();
    readonly Dictionary<Kind, Sprite[]> fr = new Dictionary<Kind, Sprite[]>();
    readonly List<KeyValuePair<SpriteRenderer, Kind>> decor = new List<KeyValuePair<SpriteRenderer, Kind>>();

    Camera cam;
    AudioSource sfx, music;
    AudioClip cHit, cHurt, cBoom, cPower;
    Sprite px, sArrow, sStar; Sprite[] heroSp;
    GameObject menuRoot, arenaRoot, pl; SpriteRenderer plSr, prevSr; Transform floorTf, borderTf;
    Transform[] dust; float[] dustSpd;
    GUIStyle sL, sB; int fs;

    State state = State.Menu;
    int hero, diff, score, kills, wave, high, toSpawn, pmax, php, pdmg, pmulti;
    int[] opts = new int[3];
    float ax, ay = 4.2f, spawnT, banner, shake, pInv, fireT, shieldT, dashCd, pRate, pSpeed;
    Vector2 pp;

    // ---------- старт ----------
    void Start()
    {
        cam = Camera.main;
        if (cam == null) { var c = new GameObject("Camera"); c.tag = "MainCamera"; cam = c.AddComponent<Camera>(); }
        if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
        cam.orthographic = true; cam.orthographicSize = 5;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.07f, 0.05f, 0.12f);
        cam.transform.position = new Vector3(0, 0, -10);

        var bosses = Tex("bosses"); var heroes = Tex("heroes"); var traps = Tex("traps");
        if (bosses == null || heroes == null || traps == null)
        {
            Debug.LogError("ArenaGame: не найдены файлы в Assets/Resources/WhackDungeon/. Скопируй папку Assets из архива.");
            enabled = false; return;
        }
        fr[Kind.Blue] = new[] { Sp(bosses, 0, 0, 16, 16), Sp(bosses, 16, 0, 16, 16) };
        fr[Kind.Green] = new[] { Sp(bosses, 32, 0, 16, 16), Sp(bosses, 48, 0, 16, 16) };
        fr[Kind.Ghost] = new[] { Sp(bosses, 0, 16, 16, 32), Sp(bosses, 16, 16, 16, 32) };
        fr[Kind.Rock] = new[] { Sp(bosses, 32, 16, 32, 32), Sp(bosses, 64, 16, 32, 32) };
        sStar = Sp(bosses, 64, 0, 16, 16);
        sArrow = Sp(traps, 0, 0, 16, 16);
        heroSp = new[] { Sp(heroes, 0, 0, 16, 16), Sp(heroes, 16, 0, 16, 16), Sp(heroes, 32, 0, 16, 16), Sp(heroes, 48, 0, 16, 16) };

        var white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); white.filterMode = FilterMode.Point;
        px = Sprite.Create(white, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);

        cHit = Resources.Load<AudioClip>(Path + "hit"); cHurt = Resources.Load<AudioClip>(Path + "hurt");
        cBoom = Resources.Load<AudioClip>(Path + "boom"); cPower = Resources.Load<AudioClip>(Path + "power");
        sfx = gameObject.AddComponent<AudioSource>();
        music = gameObject.AddComponent<AudioSource>();
        music.clip = Resources.Load<AudioClip>(Path + "music"); music.loop = true; music.volume = 0.3f;
        if (music.clip != null) music.Play();

        float hw = cam.orthographicSize * cam.aspect;
        dust = new Transform[40]; dustSpd = new float[40];
        for (int i = 0; i < dust.Length; i++)
        {
            var go = new GameObject("dust"); var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = px; sr.color = new Color(1, 1, 1, Random.Range(0.06f, 0.25f)); sr.sortingOrder = -30;
            go.transform.localScale = Vector3.one * Random.Range(0.04f, 0.1f);
            go.transform.position = new Vector3(Random.Range(-hw, hw), Random.Range(-5.5f, 5.5f), 0);
            dust[i] = go.transform; dustSpd[i] = Random.Range(0.2f, 0.8f);
        }

        // арена
        arenaRoot = new GameObject("Arena");
        borderTf = MakeRect(arenaRoot.transform, new Color(0.45f, 0.4f, 0.6f), -21);
        floorTf = MakeRect(arenaRoot.transform, new Color(0.17f, 0.14f, 0.25f), -20);
        pl = new GameObject("Player"); pl.transform.SetParent(arenaRoot.transform);
        plSr = pl.AddComponent<SpriteRenderer>(); pl.transform.localScale = Vector3.one * 1.6f;

        // меню: герой и монстры для красоты
        menuRoot = new GameObject("Menu");
        var hp = new GameObject("heroPreview"); hp.transform.SetParent(menuRoot.transform);
        hp.transform.position = new Vector3(0, 2.1f, 0); hp.transform.localScale = Vector3.one * 3f;
        prevSr = hp.AddComponent<SpriteRenderer>();
        Decor(Kind.Blue, -5.2f, 2.0f, 2f); Decor(Kind.Green, -3.2f, 1.6f, 1.8f);
        Decor(Kind.Ghost, 3.2f, 1.9f, 1.8f); Decor(Kind.Rock, 5.4f, 2.0f, 1.4f);

        hero = Mathf.Clamp(PlayerPrefs.GetInt("arena_hero", 0), 0, 3);
        diff = Mathf.Clamp(PlayerPrefs.GetInt("arena_diff", 1), 0, 2);
        prevSr.sprite = heroSp[hero];
        SetState(State.Menu);
    }

    Transform MakeRect(Transform parent, Color c, int order)
    {
        var go = new GameObject("rect"); go.transform.SetParent(parent);
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = px; sr.color = c; sr.sortingOrder = order;
        return go.transform;
    }

    void Decor(Kind k, float x, float y, float s)
    {
        var go = new GameObject("decor"); go.transform.SetParent(menuRoot.transform);
        go.transform.position = new Vector3(x, y, 0); go.transform.localScale = Vector3.one * s;
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = fr[k][0];
        decor.Add(new KeyValuePair<SpriteRenderer, Kind>(sr, k));
    }

    Texture2D Tex(string n) { var t = Resources.Load<Texture2D>(Path + n); if (t != null) t.filterMode = FilterMode.Point; return t; }
    Sprite Sp(Texture2D tx, int x, int yTop, int w, int h)
    { return Sprite.Create(tx, new Rect(x, tx.height - yTop - h, w, h), new Vector2(0.5f, 0.5f), 16f); }

    void SetState(State s)
    {
        state = s;
        bool menu = s == State.Menu || s == State.Help;
        menuRoot.SetActive(menu); arenaRoot.SetActive(!menu);
        if (menu) ClearAll();
    }

    // ---------- ввод ----------
    Vector2 MoveInput()
    {
        float x = 0, y = 0;
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) x -= 1;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) x += 1;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) y -= 1;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) y += 1;
        }
#else
        x = Input.GetAxisRaw("Horizontal"); y = Input.GetAxisRaw("Vertical");
#endif
        var v = new Vector2(x, y);
        return v.sqrMagnitude > 1 ? v.normalized : v;
    }

    bool PausePressed()
    {
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current; return k != null && (k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame);
#else
        return Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
#endif
    }

    bool DashPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current; return k != null && k.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Space);
#endif
    }

    bool Firing(out Vector2 pos)
    {
#if ENABLE_INPUT_SYSTEM
        var m = Mouse.current; pos = m != null ? m.position.ReadValue() : Vector2.zero;
        return m != null && m.leftButton.isPressed;
#else
        pos = Input.mousePosition; return Input.GetMouseButton(0);
#endif
    }

    // ---------- главный цикл ----------
    void Update()
    {
        float raw = Time.deltaTime;
        float hw = cam.orthographicSize * cam.aspect;
        for (int i = 0; i < dust.Length; i++)
        {
            var p = dust[i].position; p.y -= dustSpd[i] * raw;
            if (p.y < -5.5f) { p.y = 5.5f; p.x = Random.Range(-hw, hw); }
            dust[i].position = p;
        }
        UpdateBits(raw);
        for (int i = pops.Count - 1; i >= 0; i--) { pops[i].t += raw; if (pops[i].t > 1f) pops.RemoveAt(i); }
        shake = Mathf.Max(0, shake - raw);
        Vector2 sh = Random.insideUnitCircle * shake * 0.5f;
        cam.transform.position = new Vector3(sh.x, sh.y, -10);

        if (state == State.Menu || state == State.Help)
        {
            prevSr.transform.position = new Vector3(0, 2.1f + Mathf.Sin(Time.time * 3f) * 0.1f, 0);
            foreach (var d in decor) { var f = fr[d.Value]; d.Key.sprite = f[(int)(Time.time * 4f) % f.Length]; }
            return;
        }
        if (state == State.Play)
        {
            if (PausePressed()) { SetState(State.Paused); return; }
            Sim(raw);
        }
        else if (state == State.Paused && PausePressed()) SetState(State.Play);
    }

    void Sim(float dt)
    {
        pInv -= dt; fireT -= dt; dashCd -= dt; shieldT -= dt; banner -= dt;

        // движение игрока
        Vector2 mv = MoveInput();
        if (DashPressed() && dashCd <= 0) { shieldT = 2f; dashCd = 60f; pInv = Mathf.Max(pInv, 2f); Play(cPower, 0.9f); Burst(pp, Color.cyan, 20); Popup("ЩИТ!", pp, Color.cyan); }
        pp += mv * pSpeed * dt;
        pp.x = Mathf.Clamp(pp.x, -ax + 0.5f, ax - 0.5f); pp.y = Mathf.Clamp(pp.y, -ay + 0.5f, ay - 0.6f);
        pl.transform.position = pp;

        // прицел и стрельба
        Vector2 sp; bool fire = Firing(out sp);
        Vector2 aim = cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, 10f));
        plSr.flipX = aim.x < pp.x;
        plSr.sortingOrder = 100 + Mathf.RoundToInt(-pp.y * 10);
        var pc = Color.white; if (shieldT > 0) pc = new Color(0.5f, 0.9f, 1f); else pc.a = (pInv > 0 && Mathf.FloorToInt(pInv * 12f) % 2 == 0) ? 0.35f : 1f; plSr.color = pc;
        if (fire && fireT <= 0)
        {
            fireT = pRate;
            Vector2 d = aim - pp; if (d.sqrMagnitude < 0.01f) d = Vector2.right;
            float baseA = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            for (int i = 0; i < pmulti; i++)
            {
                float a = baseA + (i - (pmulti - 1) / 2f) * 12f;
                var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                var go = new GameObject("arrow"); var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sArrow; sr.sortingOrder = 500;
                go.transform.position = pp + dir * 0.5f; go.transform.rotation = Quaternion.Euler(0, 0, a + 180f);
                bullets.Add(new Bullet { tf = go.transform, vel = dir * 13f, life = 1.2f, dmg = pdmg });
            }
            Play(cHit, 0.35f);
        }

        // спавн
        spawnT -= dt;
        if (toSpawn > 0 && spawnT <= 0) { SpawnEnemy(); toSpawn--; spawnT = Mathf.Max(0.25f, 0.9f - wave * 0.03f); }
        if (toSpawn <= 0 && ens.Count == 0) { WaveCleared(); return; }

        // стрелы
        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            var b = bullets[i];
            b.tf.position += (Vector3)(b.vel * dt); b.life -= dt;
            Vector2 bp = b.tf.position; bool dead = b.life <= 0 || Mathf.Abs(bp.x) > ax || Mathf.Abs(bp.y) > ay;
            if (!dead)
                for (int j = ens.Count - 1; j >= 0; j--)
                {
                    var e = ens[j];
                    if (!e.ghostly && (e.p - bp).magnitude < e.rad + 0.15f)
                    {
                        e.hp -= b.dmg; e.flash = 0.12f; e.kb += b.vel.normalized * 4f;
                        Burst(bp, Color.white, 3); dead = true;
                        if (e.hp <= 0) KillEnemy(e); else Play(cHit, 0.3f);
                        break;
                    }
                }
            if (dead) { Destroy(b.tf.gameObject); bullets.RemoveAt(i); }
        }

        // враги
        for (int i = 0; i < ens.Count; i++)
        {
            var e = ens[i];
            Vector2 dir = (pp - e.p).normalized;
            if (e.kind == Kind.Ghost) { float w = Mathf.Sin(Time.time * 3f + e.seed) * 0.7f; dir = new Vector2(dir.x * Mathf.Cos(w) - dir.y * Mathf.Sin(w), dir.x * Mathf.Sin(w) + dir.y * Mathf.Cos(w)); }
            if (e.ghostly)
            {
                e.shotT -= dt;
                if (e.shotT <= 0)
                {
                    FireEShot(e.p); e.shots--; e.shotT = 0.8f;
                    if (e.shots <= 0) { e.ghostly = false; Popup("Призрак стал уязвим!", e.p, new Color(0.8f, 0.5f, 1f)); }
                }
            }
            e.p += (dir * (e.ghostly ? e.speed * 0.5f : e.speed) + e.kb) * dt; e.kb *= Mathf.Max(0, 1f - 8f * dt);
            for (int j = i + 1; j < ens.Count; j++)
            {
                var o = ens[j]; Vector2 d = e.p - o.p; float m = (e.rad + o.rad) * 0.7f, dist = d.magnitude;
                if (dist < m && dist > 0.001f) { Vector2 push = d / dist * (m - dist) * 0.5f; e.p += push; o.p -= push; }
            }
            e.tf.position = e.p; e.anim += dt; e.flash -= dt;
            e.sr.sprite = e.fr[(int)(e.anim * 4f) % e.fr.Length];
            e.sr.flipX = pp.x < e.p.x; e.sr.sortingOrder = 100 + Mathf.RoundToInt(-e.p.y * 10);
            var ec = e.flash > 0 ? new Color(1, 0.4f, 0.4f) : Color.white; if (e.ghostly) ec.a = 0.3f; e.sr.color = ec;
            if (pInv <= 0 && !e.ghostly && (e.p - pp).magnitude < e.rad + 0.35f) { Hurt(e.dmg); if (state != State.Play) return; }
        }

        // выстрелы призраков
        for (int i = eshots.Count - 1; i >= 0; i--)
        {
            var es = eshots[i]; es.tf.position += (Vector3)(es.vel * dt); es.life -= dt;
            Vector2 ep = es.tf.position;
            if (pInv <= 0 && (ep - pp).magnitude < 0.4f)
            {
                eshots.RemoveAt(i); Destroy(es.tf.gameObject);
                Burst(ep, new Color(0.85f, 0.4f, 1f), 8); Hurt(1);
                if (state != State.Play) return;
                continue;
            }
            if (es.life <= 0 || Mathf.Abs(ep.x) > ax || Mathf.Abs(ep.y) > ay) { eshots.RemoveAt(i); Destroy(es.tf.gameObject); }
        }

        // подбираемые звёзды
        for (int i = picks.Count - 1; i >= 0; i--)
        {
            var k = picks[i]; k.life -= dt;
            k.tf.position += new Vector3(0, Mathf.Sin(Time.time * 6f) * 0.2f * dt, 0);
            if (((Vector2)k.tf.position - pp).magnitude < 0.7f)
            {
                if (php < pmax) { php++; Popup("+1 жизнь", pp, Color.green); } else { score += 20; Popup("+20", pp, Color.yellow); }
                Play(cPower, 0.7f); Burst(k.tf.position, Color.yellow, 12); Destroy(k.tf.gameObject); picks.RemoveAt(i);
            }
            else if (k.life <= 0) { Destroy(k.tf.gameObject); picks.RemoveAt(i); }
        }
    }

    // ---------- логика игры ----------
    void StartGame()
    {
        ClearAll();
        ax = Mathf.Min(8.5f, cam.orthographicSize * cam.aspect - 0.3f);
        floorTf.localScale = new Vector3(ax * 2, ay * 2, 1); borderTf.localScale = new Vector3(ax * 2 + 0.3f, ay * 2 + 0.3f, 1);
        pmax = php = DiffHp[diff]; pdmg = 1; pRate = 0.3f; pSpeed = 5f; pmulti = 1;
        pp = Vector2.zero; pInv = 1f; dashCd = 0; shieldT = 0; fireT = 0.3f;
        score = 0; kills = 0; wave = 1; plSr.sprite = heroSp[hero];
        high = PlayerPrefs.GetInt("arena_high_" + diff, 0);
        StartWave(); SetState(State.Play);
    }

    void StartWave() { toSpawn = 4 + wave * 3; spawnT = 1f; banner = 1.8f; }

    void WaveCleared()
    {
        score += wave * 25;
        if (php < pmax) php++;
        wave++;
        var pool = new List<int> { 0, 1, 2, 3 }; if (pmulti < 5) pool.Add(4);
        for (int i = 0; i < 3; i++) { int r = Random.Range(0, pool.Count); opts[i] = pool[r]; pool.RemoveAt(r); }
        Play(cPower, 0.8f);
        SetState(State.Upgrade);
    }

    string UpgradeText(int u)
    {
        switch (u)
        {
            case 0: return "Урон +1  (сейчас " + pdmg + ")";
            case 1: return "Стреляешь на 25% быстрее";
            case 2: return "Скорость бега +15%";
            case 3: return "+1 макс. жизнь и лечение";
            default: return "Ещё одна стрела веером  (сейчас " + pmulti + ")";
        }
    }

    void ApplyUpgrade(int u)
    {
        if (u == 0) pdmg++; else if (u == 1) pRate *= 0.75f; else if (u == 2) pSpeed *= 1.15f;
        else if (u == 3) { pmax++; php = pmax; } else pmulti++;
        StartWave(); pInv = 1f; fireT = 0.3f; SetState(State.Play);
    }

    void SpawnEnemy()
    {
        var pool = new List<KeyValuePair<Kind, int>> { new KeyValuePair<Kind, int>(Kind.Blue, 10) };
        if (wave >= 2) pool.Add(new KeyValuePair<Kind, int>(Kind.Green, 6));
        if (wave >= 4) pool.Add(new KeyValuePair<Kind, int>(Kind.Ghost, 5));
        if (wave >= 6) pool.Add(new KeyValuePair<Kind, int>(Kind.Rock, 2));
        int total = 0; foreach (var kv in pool) total += kv.Value;
        int r = Random.Range(0, total); Kind k = Kind.Blue;
        foreach (var kv in pool) { if (r < kv.Value) { k = kv.Key; break; } r -= kv.Value; }

        float speed = 1.7f, rad = 0.5f, scale = 1.6f; int hp = 6, dmg = 1, pts = 10;
        switch (k)
        {
            case Kind.Blue: dmg = 2; break;
            case Kind.Green: speed = 6f; rad = 0.45f; hp = 1; pts = 15; break;
            case Kind.Ghost: speed = 2.3f; scale = 1.4f; hp = 3; pts = 25; break;
            case Kind.Rock: speed = 1f; rad = 1.1f; scale = 1.5f; hp = 84; dmg = 4; pts = 80; break;
        }
        var e = new Enemy { kind = k, fr = fr[k], rad = rad, dmg = dmg, pts = pts, seed = Random.value * 6f };
        e.hp = Mathf.RoundToInt(hp * (1f + 0.12f * (wave - 1)));
        e.speed = speed * (1f + 0.02f * wave) * DiffSpd[diff];
        var go = new GameObject(k.ToString()); e.tf = go.transform; e.sr = go.AddComponent<SpriteRenderer>();
        e.sr.sprite = e.fr[0]; e.tf.localScale = Vector3.one * scale;
        for (int tries = 0; tries < 8; tries++)
        {
            e.p = Random.value < 0.5f
                ? new Vector2(Random.value < 0.5f ? -ax + 0.6f : ax - 0.6f, Random.Range(-ay, ay))
                : new Vector2(Random.Range(-ax, ax), Random.value < 0.5f ? -ay + 0.6f : ay - 0.6f);
            if ((e.p - pp).magnitude > 4f) break;
        }
        if (k == Kind.Ghost) { e.ghostly = true; e.shots = 3; e.shotT = 0.6f; }
        e.tf.position = e.p; ens.Add(e);
    }

    void FireEShot(Vector2 from)
    {
        Vector2 dir = (pp - from).normalized;
        var go = new GameObject("eshot"); var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = px; sr.color = new Color(0.85f, 0.4f, 1f); sr.sortingOrder = 400;
        go.transform.position = from; go.transform.localScale = Vector3.one * 0.35f; go.transform.rotation = Quaternion.Euler(0, 0, 45f);
        eshots.Add(new Bullet { tf = go.transform, vel = dir * 6f, life = 3f, dmg = 1 });
        Play(cPower, 0.35f);
    }

    void KillEnemy(Enemy e)
    {
        score += e.pts; kills++;
        Popup("+" + e.pts, e.p, Color.white);
        Burst(e.p, e.kind == Kind.Green ? Color.green : e.kind == Kind.Rock ? Color.gray : new Color(0.5f, 0.7f, 1f), e.kind == Kind.Rock ? 30 : 14);
        if (e.kind == Kind.Rock) shake = 0.3f;
        Play(cBoom, 0.4f);
        if (e.kind == Kind.Rock || Random.value < 0.08f)
        {
            var go = new GameObject("star"); var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = sStar; sr.sortingOrder = 50;
            go.transform.position = e.p; go.transform.localScale = Vector3.one * 1.2f;
            picks.Add(new Pick { tf = go.transform, life = 8f });
        }
        ens.Remove(e); Destroy(e.tf.gameObject);
    }

    void Hurt(int d)
    {
        php -= d; pInv = 1.2f; shake = 0.35f;
        Popup("-" + d, pp, Color.red); Burst(pp, Color.red, 16); Play(cHurt, 1f);
        if (php <= 0)
        {
            if (score > high) { high = score; PlayerPrefs.SetInt("arena_high_" + diff, high); PlayerPrefs.Save(); }
            Play(cBoom, 1f); SetState(State.Over);
        }
    }

    void ClearAll()
    {
        foreach (var e in ens) Destroy(e.tf.gameObject); ens.Clear();
        foreach (var b in bullets) Destroy(b.tf.gameObject); bullets.Clear();
        foreach (var k in picks) Destroy(k.tf.gameObject); picks.Clear();
        foreach (var b in eshots) Destroy(b.tf.gameObject); eshots.Clear();
    }

    void Play(AudioClip c, float vol) { if (c == null) return; sfx.pitch = Random.Range(0.9f, 1.15f); sfx.PlayOneShot(c, vol); }
    void Popup(string s, Vector3 p, Color c) { pops.Add(new Pop { text = s, pos = p, col = c }); }

    void Burst(Vector3 p, Color c, int n)
    {
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("bit"); var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = px; sr.color = c; sr.sortingOrder = 1000;
            go.transform.position = p; go.transform.localScale = Vector3.one * Random.Range(0.1f, 0.25f);
            bits.Add(new Bit { tf = go.transform, sr = sr, vel = Random.insideUnitCircle.normalized * Random.Range(2f, 6f), life = Random.Range(0.3f, 0.6f) });
        }
    }

    void UpdateBits(float dt)
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            var b = bits[i]; b.t += dt;
            if (b.t >= b.life) { Destroy(b.tf.gameObject); bits.RemoveAt(i); continue; }
            b.tf.position += (Vector3)(b.vel * dt); b.vel *= 1f - 3f * dt;
            var c = b.sr.color; c.a = 1f - b.t / b.life; b.sr.color = c;
        }
    }

    // ---------- интерфейс и меню ----------
    void Label(string text, Rect r, int size, TextAnchor a, Color c)
    {
        if (sL == null) sL = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = true };
        sL.fontSize = size; sL.alignment = a;
        sL.normal.textColor = new Color(0, 0, 0, c.a); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, sL);
        sL.normal.textColor = c; GUI.Label(r, text, sL);
    }

    bool Btn(string text, float y, float wMul = 1f)
    {
        if (sB == null) sB = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        sB.fontSize = fs;
        float w = Mathf.Max(Screen.width * 0.4f, fs * 12f) * wMul;
        return GUI.Button(new Rect((Screen.width - w) / 2f, y, w, fs * 1.7f), text, sB);
    }

    void OnGUI()
    {
        if (!enabled) return;
        fs = Mathf.Max(14, Screen.height / 24); float W = Screen.width, H = Screen.height, step = fs * 2f;

        foreach (var p in pops)
        {
            Vector3 s = cam.WorldToScreenPoint(p.pos); var c = p.col; c.a = 1f - p.t;
            Label(p.text, new Rect(s.x - 150, H - s.y - fs - p.t * 60f, 300, fs * 2), fs, TextAnchor.UpperCenter, c);
        }

        if (state == State.Menu)
        {
            Label("ПОДЗЕМНАЯ АРЕНА", new Rect(0, H * 0.03f, W, fs * 3), (int)(fs * 2f), TextAnchor.UpperCenter, Color.yellow);
            Label("Выживи как можно дольше", new Rect(0, H * 0.03f + fs * 2.6f, W, fs * 2), fs, TextAnchor.UpperCenter, Color.white);
            float y = H * 0.47f;
            if (Btn("ИГРАТЬ", y)) StartGame();
            if (Btn("Герой: " + HeroNames[hero], y + step)) { hero = (hero + 1) % 4; prevSr.sprite = heroSp[hero]; PlayerPrefs.SetInt("arena_hero", hero); }
            if (Btn("Сложность: " + DiffNames[diff], y + step * 2)) { diff = (diff + 1) % 3; PlayerPrefs.SetInt("arena_diff", diff); }
            if (Btn("Как играть", y + step * 3)) SetState(State.Help);
            if (Btn("Выход", y + step * 4))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            Label("Рекорд (" + DiffNames[diff] + "): " + PlayerPrefs.GetInt("arena_high_" + diff, 0), new Rect(0, y + step * 5.1f, W, fs * 2), fs, TextAnchor.UpperCenter, Color.cyan);
            Label("Спрайты и звуки: Double Dot Studios, CC BY 4.0", new Rect(0, H - fs * 1.6f, W, fs * 2), fs / 2 + 4, TextAnchor.UpperCenter, Color.gray);
            return;
        }

        if (state == State.Help)
        {
            Label("КАК ИГРАТЬ", new Rect(0, H * 0.04f, W, fs * 3), (int)(fs * 1.8f), TextAnchor.UpperCenter, Color.yellow);
            Label("WASD или стрелки: ходить\nМышь: целиться, левая кнопка: стрелять (можно зажать)\nПробел: щит, неуязвимость на 2 секунды (перезарядка 1 минута)\nEsc или P: пауза\n\nМонстры идут на тебя волнами. Касание отнимает жизнь.\nПосле каждой волны выбираешь одно улучшение из трёх.\nЗвёзды, выпавшие из монстров, лечат.\nГолем (с 6-й волны) очень живучий и бьёт больно.\nПризрак сначала прозрачен и неуязвим: он стреляет в тебя 3 раза, потом его можно бить.",
                  new Rect(W * 0.1f, H * 0.18f, W * 0.8f, H * 0.6f), fs, TextAnchor.UpperCenter, Color.white);
            if (Btn("Назад", H * 0.82f)) SetState(State.Menu);
            return;
        }

        // HUD
        Label("Очки: " + score + "   Волна: " + wave, new Rect(15, 10, W * 0.5f, fs * 2), fs, TextAnchor.UpperLeft, Color.white);
        for (int i = 0; i < pmax; i++)
        {
            GUI.color = i < php ? new Color(0.9f, 0.1f, 0.2f) : new Color(0.3f, 0.1f, 0.15f);
            GUI.DrawTexture(new Rect(W - fs * 1.3f * (i + 1) - 10, 14, fs, fs), Texture2D.whiteTexture);
        }
        float dashFill = Mathf.Clamp01(1f - dashCd / 60f);
        Label(dashCd <= 0 ? "ЩИТ ГОТОВ (Пробел)" : "Щит: " + Mathf.CeilToInt(dashCd) + " с", new Rect(15, H - fs * 2.4f, fs * 14, fs * 1.5f), fs * 3 / 4, TextAnchor.UpperLeft, dashFill >= 1f ? Color.cyan : Color.gray);
        GUI.color = new Color(0.2f, 0.2f, 0.3f); GUI.DrawTexture(new Rect(15, H - fs * 1.2f, fs * 8, fs * 0.5f), Texture2D.whiteTexture);
        GUI.color = dashFill >= 1f ? Color.cyan : Color.gray; GUI.DrawTexture(new Rect(15, H - fs * 1.2f, fs * 8 * dashFill, fs * 0.5f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        if (state == State.Play && banner > 0)
            Label("ВОЛНА " + wave, new Rect(0, H * 0.4f, W, fs * 3), (int)(fs * 2f), TextAnchor.UpperCenter, new Color(1, 1, 0, Mathf.Clamp01(banner)));
        if (state == State.Play && php == 1) Label("Осталась 1 жизнь!", new Rect(0, H - fs * 2.2f, W, fs * 2), fs, TextAnchor.UpperCenter, Color.red);

        if (state == State.Paused)
        {
            Label("ПАУЗА", new Rect(0, H * 0.22f, W, fs * 3), (int)(fs * 2f), TextAnchor.UpperCenter, Color.yellow);
            if (Btn("Продолжить", H * 0.42f)) SetState(State.Play);
            if (Btn("В меню", H * 0.42f + step)) SetState(State.Menu);
        }
        else if (state == State.Upgrade)
        {
            Label("ВОЛНА " + (wave - 1) + " ПРОЙДЕНА!", new Rect(0, H * 0.12f, W, fs * 3), (int)(fs * 1.8f), TextAnchor.UpperCenter, Color.green);
            Label("Выбери улучшение", new Rect(0, H * 0.12f + fs * 2.6f, W, fs * 2), fs, TextAnchor.UpperCenter, Color.white);
            for (int i = 0; i < 3; i++) if (Btn(UpgradeText(opts[i]), H * 0.38f + step * 1.2f * i, 1.4f)) { ApplyUpgrade(opts[i]); break; }
        }
        else if (state == State.Over)
        {
            Label("ТЫ ПОГИБ", new Rect(0, H * 0.14f, W, fs * 3), (int)(fs * 2f), TextAnchor.UpperCenter, Color.red);
            Label("Волна: " + wave + "     Убито: " + kills + "\nОчки: " + score + (score >= high && score > 0 ? "  (НОВЫЙ РЕКОРД!)" : "     Рекорд: " + high),
                  new Rect(0, H * 0.3f, W, fs * 5), (int)(fs * 1.2f), TextAnchor.UpperCenter, Color.white);
            if (Btn("Играть снова", H * 0.55f)) StartGame();
            if (Btn("В меню", H * 0.55f + step)) SetState(State.Menu);
        }
    }
}
