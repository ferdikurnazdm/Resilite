using Resilite;

Console.WriteLine("==============================================");
Console.WriteLine("       RESILITE - SCENARIO TESTS");
Console.WriteLine("==============================================");

var scenarios = new (string Name, Func<Task> Execute)[]
{
    ("Timeout", Scenario_Timeout_VariationsAsync),

    ("Retry", Scenario_Retry_ExponentialBackoffAsync),

    ("Circuit Breaker", Scenario_CircuitBreaker_FullLifecycleAsync),

    ("Combined Pipeline", Scenario_CombinedPipeline_SuccessAndFailureAsync),

    ("Pipeline Isolation", Scenario_Pipeline_IsolationAsync),

    ("Cancellation", Scenario_CancellationAsync),

    ("Fallback", Scenario_FallbackAsync),

    ("Async Fallback", Scenario_Fallback_AlternativeActionAsync),

    ("Fallback On Success", Scenario_Fallback_OnSuccessAsync),

    ("Combined Pipeline With Fallback", Scenario_Fallback_CombinedPipelineAsync)
};

var passed = 0;

var failed = 0;

foreach (var scenario in scenarios)
{
    Console.WriteLine("\n----------------------------------------------");

    try
    {
        await scenario.Execute();

        passed++;

        Console.WriteLine($"[PASS] {scenario.Name}");
    }
    catch (Exception ex)
    {
        failed++;

        Console.WriteLine($"[FAIL] {scenario.Name}");
        Console.WriteLine($"{ex.GetType().Name}: {ex.Message}");
    }
}

Console.WriteLine("\n==============================================");
Console.WriteLine("              TEST SUMMARY");
Console.WriteLine("==============================================");
Console.WriteLine($"Total  : {scenarios.Length}");
Console.WriteLine($"Passed : {passed}");
Console.WriteLine($"Failed : {failed}");
Console.WriteLine("==============================================");

Environment.ExitCode = failed == 0 ? 0 : 1;




/// <summary>
/// SENARYO 1: Zaman aşımı sınırları içinde biten işler başarılı döner, aşanlar TimeoutException fırlatır.
/// </summary>
static async Task Scenario_Timeout_VariationsAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 1] Timeout Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddTimeout(options =>
        {
            options.Timeout = TimeSpan.FromSeconds(1);
        })
        .Build();

    // A: Başarılı işlem
    var result = await pipeline.ExecuteAsync(async ct =>
    {
        await Task.Delay(300, ct);

        return "İşlem zamanında tamamlandı.";
    });

    Console.WriteLine($"[BAŞARILI]: {result}");

    // B: Timeout
    try
    {
        await pipeline.ExecuteAsync(async ct =>
        {
            await Task.Delay(2000, ct);
        });

        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Timeout gerçekleşmedi.");
    }
    catch (ResilienceTimeoutException ex)
    {
        Console.WriteLine(
            $"[BAŞARILI] Timeout yakalandı: {ex.Message}");
    }
}

/// <summary>
/// SENARYO 2: Retry politikasının başarısız denemelerden sonra başarıya ulaşması ve backoff süresi.
/// </summary>
static async Task Scenario_Retry_ExponentialBackoffAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 2] Retry ve Exponential Backoff Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddRetry(options =>
        {
            options.MaxRetryAttempts = 4;

            options.Delay = TimeSpan.FromMilliseconds(200);

            options.UseExponentialBackoff = true;

            options.Jitter = JitterMode.None;

            options.ShouldHandle = ex => ex is IOException;
        })
        .Build();

    var attempt = 0;

    var stopwatch = System.Diagnostics.Stopwatch.StartNew();

    var result = await pipeline.ExecuteAsync(ct =>
    {
        attempt++;

        Console.WriteLine(
            $"-> Deneme #{attempt} | " +
            $"Geçen süre: {stopwatch.ElapsedMilliseconds} ms");

        if (attempt < 4)
        {
            throw new IOException(
                $"Port hatası - Deneme {attempt}");
        }

        return Task.FromResult("Veri akışı sağlandı.");
    });

    if (attempt != 4)
    {
        throw new InvalidOperationException(
            $"TEST BAŞARISIZ: Beklenen 4, gerçekleşen {attempt}.");
    }

    Console.WriteLine($"[BAŞARILI]: {result}");
    Console.WriteLine($"Toplam deneme: {attempt}");
    Console.WriteLine(
        $"Toplam süre: {stopwatch.ElapsedMilliseconds} ms");
}

/// <summary>
/// SENARYO 3: Circuit Breaker'ın kapanması, açılması ve tetiklenme mekanizması.
/// </summary>
static async Task Scenario_CircuitBreaker_FullLifecycleAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 3] Circuit Breaker Yaşam Döngüsü");

    var pipeline = new ResiliencePipelineBuilder()
        .AddCircuitBreaker(options =>
        {
            options.FailureThreshold = 2;
            options.BreakDuration = TimeSpan.FromSeconds(3);
            options.ShouldHandle = ex => ex is IOException;
        })
        .Build();

    // 1. ve 2. başarısız işlem
    for (var i = 1; i <= 2; i++)
    {
        try
        {
            await pipeline.ExecuteAsync<string>(ct =>
                throw new IOException($"Cihaz arızası #{i}"));
        }
        catch (IOException ex)
        {
            Console.WriteLine($"[HATA #{i}]: {ex.Message}");
        }
    }

    // Devre artık açık olmalı.
    var actionExecuted = false;

    try
    {
        await pipeline.ExecuteAsync(ct =>
        {
            actionExecuted = true;

            return Task.FromResult("İşlem çalıştı.");
        });

        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Devre açılmadı.");
    }
    catch (BrokenCircuitException ex)
    {
        Console.WriteLine($"[OPEN]: {ex.Message}");
    }

    if (actionExecuted)
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Açık devrede işlem çalıştırıldı.");
    }

    // Devrenin açık kalma süresinin dolmasını bekle.
    Console.WriteLine(
        "[BEKLENİYOR] BreakDuration tamamlanıyor...");

    await Task.Delay(3500);

    // Yeni çağrıda devre doğrudan kapanmalı.
    var result = await pipeline.ExecuteAsync(ct =>
        Task.FromResult("Cihaz yeniden yanıt veriyor."));

    Console.WriteLine($"[CLOSED]: {result}");

    Console.WriteLine(
        "[BAŞARILI] Circuit Breaker yaşam döngüsü tamamlandı.");
}

/// <summary>
/// SENARYO 4: Timeout + Retry + Circuit Breaker üçlüsünün kusursuz sarmallama (Pipeline) entegrasyonu.
/// </summary>
static async Task Scenario_CombinedPipeline_SuccessAndFailureAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 4] Combined Pipeline Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddCircuitBreaker(options =>
        {
            options.FailureThreshold = 3;
            options.BreakDuration = TimeSpan.FromSeconds(5);

            options.ShouldHandle = ex =>
                ex is ResilienceTimeoutException;
        })
        .AddRetry(options =>
        {
            options.MaxRetryAttempts = 2;
            options.Delay = TimeSpan.FromMilliseconds(100);
            options.UseExponentialBackoff = false;

            options.ShouldHandle = ex =>
                ex is ResilienceTimeoutException;
        })
        .AddTimeout(options =>
        {
            options.Timeout = TimeSpan.FromSeconds(1.5);
        })
        .Build();

    var callCount = 0;

    var result = await pipeline.ExecuteAsync(async ct =>
    {
        callCount++;

        Console.WriteLine($"-> Deneme #{callCount}");

        if (callCount < 3)
        {
            Console.WriteLine("   Timeout bekleniyor...");

            await Task.Delay(2000, ct);
        }

        return "Kombine işlem başarılı.";
    });

    if (callCount != 3)
    {
        throw new InvalidOperationException(
            $"TEST BAŞARISIZ: Beklenen 3, gerçekleşen {callCount}.");
    }

    Console.WriteLine($"[BAŞARILI]: {result}");

    Console.WriteLine($"Toplam deneme: {callCount}");
}

static async Task Scenario_Pipeline_IsolationAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 5] Pipeline State Isolation Testi");

    var builder = new ResiliencePipelineBuilder()
        .AddCircuitBreaker(options =>
        {
            options.FailureThreshold = 1;
            options.BreakDuration = TimeSpan.FromSeconds(10);
            options.ShouldHandle = ex => ex is IOException;
        });

    var pipeline1 = builder.Build();
    var pipeline2 = builder.Build();

    try
    {
        await pipeline1.ExecuteAsync<string>(ct =>
            throw new IOException("Pipeline 1 hatası."));
    }
    catch (IOException)
    {
        Console.WriteLine("[PIPELINE 1] Devre açıldı.");
    }

    try
    {
        await pipeline1.ExecuteAsync(ct =>
            Task.FromResult("Pipeline 1 çalıştı."));

        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Pipeline 1 devresi açık değil.");
    }
    catch (BrokenCircuitException)
    {
        Console.WriteLine("[PIPELINE 1] İşlem engellendi.");
    }

    var result = await pipeline2.ExecuteAsync(ct =>
        Task.FromResult("Pipeline 2 bağımsız çalışıyor."));

    Console.WriteLine($"[PIPELINE 2] {result}");

    Console.WriteLine(
        "[BAŞARILI] Pipeline state izolasyonu doğrulandı.");
}

static async Task Scenario_CancellationAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 6] Cancellation Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddRetry(options =>
        {
            options.MaxRetryAttempts = 3;
            options.Delay = TimeSpan.FromMilliseconds(100);
            options.ShouldHandle = _ => true;
        })
        .AddTimeout(options =>
        {
            options.Timeout = TimeSpan.FromSeconds(5);
        })
        .Build();

    using var cts = new CancellationTokenSource();

    cts.CancelAfter(500);

    var attempt = 0;

    try
    {
        await pipeline.ExecuteAsync(async ct =>
        {
            attempt++;

            await Task.Delay(3000, ct);

        }, cts.Token);

        throw new InvalidOperationException(
            "TEST BAŞARISIZ: İşlem iptal edilmedi.");
    }
    catch (OperationCanceledException)
        when (cts.IsCancellationRequested)
    {
        if (attempt != 1)
        {
            throw new InvalidOperationException(
                "TEST BAŞARISIZ: İptal sonrası retry yapıldı.");
        }

        Console.WriteLine("[BAŞARILI] Kullanıcı iptali yakalandı.");

        Console.WriteLine($"Toplam deneme: {attempt}");
    }
}

/// <summary>
/// SENARYO 7: Retry hakları tükendiğinde alternatif
/// bir değerin döndürülmesi.
/// </summary>
static async Task Scenario_FallbackAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 7] Fallback Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddRetry(options =>
        {
            options.MaxRetryAttempts = 2;
            options.Delay = TimeSpan.FromMilliseconds(100);
            options.UseExponentialBackoff = false;
            options.Jitter = JitterMode.None;
            options.ShouldHandle = ex => ex is IOException;
        })
        .Build();

    var attempt = 0;

    var result = await pipeline
        .ExecuteAsync<string>(ct =>
        {
            attempt++;

            Console.WriteLine($"-> Deneme #{attempt}");

            throw new IOException(
                $"Bağlantı hatası - Deneme {attempt}");
        })
        .Fallback(
            "Varsayılan veri",
            shouldHandle: ex => ex is IOException);

    if (attempt != 3)
    {
        throw new InvalidOperationException(
            $"TEST BAŞARISIZ: Beklenen 3, gerçekleşen {attempt}.");
    }

    if (result != "Varsayılan veri")
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Fallback değeri döndürülmedi.");
    }

    Console.WriteLine($"[FALLBACK]: {result}");

    Console.WriteLine($"Toplam deneme: {attempt}");

    Console.WriteLine(
        "[BAŞARILI] Retry sonrası fallback doğrulandı.");
}

/// <summary>
/// SENARYO 8: Ana işlem başarısız olduğunda
/// asenkron alternatif işlemin çalıştırılması.
/// </summary>
static async Task Scenario_Fallback_AlternativeActionAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 8] Async Fallback Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .Build();

    var fallbackCount = 0;

    var result = await pipeline
        .ExecuteAsync<string>(ct =>
        {
            Console.WriteLine(
                "[PRIMARY] Ana servis çalıştırılıyor...");

            throw new IOException(
                "Ana servise erişilemedi.");
        })
        .FallbackAsync(
            async (ex, ct) =>
            {
                fallbackCount++;

                Console.WriteLine($"[HATA]: {ex.Message}");

                Console.WriteLine(
                    "[FALLBACK] Alternatif servis çalıştırılıyor...");

                await Task.Delay(200, ct);

                return "Önbellekten alınan veri";
            },
            shouldHandle: ex => ex is IOException);

    if (fallbackCount != 1)
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Fallback bir kez çalıştırılmadı.");
    }

    if (result != "Önbellekten alınan veri")
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Alternatif veri döndürülmedi.");
    }

    Console.WriteLine($"[BAŞARILI]: {result}");

    Console.WriteLine(
        $"Fallback çalışma sayısı: {fallbackCount}");
}

/// <summary>
/// SENARYO 9: Ana işlem başarılı olduğunda
/// fallback mekanizmasının çalıştırılmaması.
/// </summary>
static async Task Scenario_Fallback_OnSuccessAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 9] Fallback On Success Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .Build();

    var fallbackExecuted = false;

    var result = await pipeline
        .ExecuteAsync(ct =>
        {
            Console.WriteLine(
                "[PRIMARY] Ana işlem başarılı.");

            return Task.FromResult("Orijinal veri");
        })
        .FallbackAsync((ex, ct) =>
        {
            fallbackExecuted = true;

            return Task.FromResult("Alternatif veri");
        });

    if (fallbackExecuted)
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Başarılı işlemde fallback çalıştırıldı.");
    }

    if (result != "Orijinal veri")
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Orijinal sonuç korunmadı.");
    }

    Console.WriteLine($"[BAŞARILI]: {result}");

    Console.WriteLine(
        $"Fallback çalıştırıldı mı: {fallbackExecuted}");
}

/// <summary>
/// SENARYO 10: Circuit Breaker, Retry, Timeout ve
/// Fallback mekanizmalarının birlikte çalışması.
/// </summary>
static async Task Scenario_Fallback_CombinedPipelineAsync()
{
    Console.WriteLine(
        ">>> [SENARYO 10] Combined Pipeline With Fallback Testi");

    var pipeline = new ResiliencePipelineBuilder()
        .AddCircuitBreaker(options =>
        {
            options.FailureThreshold = 1;
            options.BreakDuration = TimeSpan.FromSeconds(30);

            options.ShouldHandle = ex =>
                ex is ResilienceTimeoutException;
        })
        .AddRetry(options =>
        {
            options.MaxRetryAttempts = 2;
            options.Delay = TimeSpan.FromMilliseconds(100);
            options.UseExponentialBackoff = false;
            options.Jitter = JitterMode.None;

            options.ShouldHandle = ex =>
                ex is ResilienceTimeoutException;
        })
        .AddTimeout(options =>
        {
            options.Timeout = TimeSpan.FromMilliseconds(200);
        })
        .Build();

    var attempt = 0;

    // A: Timeout ve retry haklarının tükenmesi.
    var firstResult = await pipeline
        .ExecuteAsync<string>(async ct =>
        {
            attempt++;

            Console.WriteLine($"-> Deneme #{attempt}");

            Console.WriteLine("   Timeout bekleniyor...");

            await Task.Delay(Timeout.InfiniteTimeSpan, ct);

            return "Orijinal veri";
        })
        .Fallback(
            "Servis kullanılamıyor.",
            shouldHandle: ex =>
                ex is ResilienceTimeoutException);

    if (attempt != 3)
    {
        throw new InvalidOperationException(
            $"TEST BAŞARISIZ: Beklenen 3, gerçekleşen {attempt}.");
    }

    if (firstResult != "Servis kullanılamıyor.")
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Timeout sonrası fallback çalışmadı.");
    }

    Console.WriteLine($"[FALLBACK]: {firstResult}");

    // B: Circuit Breaker açıkken fallback çalışmalı.
    var actionExecuted = false;

    var secondResult = await pipeline
        .ExecuteAsync(ct =>
        {
            actionExecuted = true;

            return Task.FromResult("Orijinal veri");
        })
        .Fallback(
            "Devre açık, alternatif veri döndürüldü.",
            shouldHandle: ex =>
                ex is BrokenCircuitException);

    if (actionExecuted)
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Açık devrede işlem çalıştırıldı.");
    }

    if (secondResult != "Devre açık, alternatif veri döndürüldü.")
    {
        throw new InvalidOperationException(
            "TEST BAŞARISIZ: Açık devrede fallback çalışmadı.");
    }

    Console.WriteLine($"[OPEN/FALLBACK]: {secondResult}");

    Console.WriteLine($"Toplam deneme: {attempt}");

    Console.WriteLine(
        "[BAŞARILI] Tüm resilience mekanizmaları doğrulandı.");
}