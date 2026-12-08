using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CiBi.Models;
using ReactiveUI;

namespace CiBi.ViewModels;

public sealed class PlanView : ReactiveObject
{
    public AiPlan Plan { get; }

    public string ShortName => Plan.ShortName;
    public string FullName => Plan.FullName;
    // 徽牌统一表示"档次"；按量付费无档次概念，统一显示"按量"（模型身份由全称承担）
    public string BadgeText => IsPayAsYouGo ? "按量" : Plan.Tier;
    public string Tier => Plan.Tier;
    public string Version => Plan.Version;
    public string Region => Plan.Region;
    public string Currency => Plan.Currency;
    public PlanType Type => Plan.Type;
    public bool IsPayAsYouGo => Plan.Type == PlanType.PayAsYouGo;
    public bool IsSubscription => Plan.Type == PlanType.Subscription;
    public bool IsMonthlyQuota => Plan.MonthlyQuotaMillions > 0;   // 官方直接给定月配额（如 MiniMax）
    public bool IsCreditPool => Plan.MonthlyCreditMillions > 0;     // 额度以 Credit 计的月池（如阶跃 Step Plan，1M Credit = ¥1）
    public bool IsAnchored => !string.IsNullOrEmpty(Plan.PaygAnchorId); // 无官方配额（或 Credit 月池），按锚定 API 单价 × 系数折算
    public int TokenMultiplier => Plan.TokenMultiplier;
    public decimal WeeklyTokensMillions => Plan.WeeklyTokensMillions;
    public decimal EffectiveWeeklyTokensMillions => Plan.EffectiveWeeklyTokensMillions;   // 含限时优惠加成
    public decimal MonthlyTokensMillions => Plan.MonthlyTokensMillions;
    public decimal OriginalPrice => Plan.PriceMonthly;

    // 按量付费单价（原始币种）
    public decimal CacheHitPrice => Plan.CacheHitPrice;
    public decimal CacheMissPrice => Plan.CacheMissPrice;
    public decimal OutputPrice => Plan.OutputPrice;
    public decimal CacheHitPricePeak => Plan.CacheHitPricePeak;
    public decimal CacheMissPricePeak => Plan.CacheMissPricePeak;
    public decimal OutputPricePeak => Plan.OutputPricePeak;

    public string OriginalPriceText => IsPayAsYouGo ? "—" : $"{CurrencySymbol(Plan.Currency)}{Plan.PriceMonthly:0.##}";
    public string ContextWindowText => Plan.ContextWindowTokens > 0 ? $"{Plan.ContextWindowTokens:#,##0} tokens" : "—";
    public string WeeklyTokensText => IsPayAsYouGo || IsMonthlyQuota || IsAnchored ? "—" : $"{Plan.EffectiveWeeklyTokensMillions:#,##0.0} M";
    // Credit 月池（Step Plan）直接显示官方月度 Credit 额度（1M Credit = ¥1），非 token 配额
    public string MonthlyTokensText => IsPayAsYouGo ? "不限"
        : IsCreditPool ? $"{Plan.MonthlyCreditMillions:#,##0} M Credit"
        : IsAnchored ? "—"
        : $"{Plan.MonthlyTokensMillions:#,##0.0} M";

    // 限时优惠提示：仅优惠生效时显示（过期后额度自动回落常态，不再提示）
    public bool HasPromo => Plan.IsPromoActive(AiPlan.BeijingToday());
    public string PromoNote => HasPromo
        ? $"限时额度 ×{Plan.QuotaPromoFactor:0.#}" + (Plan.QuotaPromoEnd is { } end ? $"（至 {end:MM/d}）" : "")
        : "";

    // Credit 月池（阶跃 Step Plan）折算所依据的按量付费模型名（锚定对象）
    public string AnchorModelName => AiPlan.All.FirstOrDefault(p => p.Id == Plan.PaygAnchorId)?.ShortName ?? Plan.Version;

    public string Subtitle => IsPayAsYouGo
        ? $"{Plan.Version} · 按量付费 · 缓存命中/未命中/输出 单价"
        : IsCreditPool
            // Credit 月池（阶跃 Step Plan）：额度以 Credit 计，按锚定模型综合单价 × 系数折算
            ? $"{Plan.Region} · {Plan.BillingCycle} · 月额度 {MonthlyTokensText} · 按 {AnchorModelName} 综合单价 ×{Plan.CreditPoolFactor:0.####} 折算"
            : IsAnchored
                ? $"{Plan.Region} · 月付 · 按 Astra API 综合单价 1/20 折算"
                : IsMonthlyQuota
                    // 官方直接给定月配额的套餐（如 MiniMax 双轨）：副标题带上模型版本，区分 M3.1-Flash 轨与 M4 轨
                    ? $"{(Plan.Version == "—" ? "" : Plan.Version + " · ")}{Plan.Region} · 月付 · 月配额 {MonthlyTokensText}"
                    : $"{(Plan.Version == "—" ? "" : Plan.Version + " · ")}{Plan.Region} · {WeeklyTokensText}/周 ×{TokenMultiplier}{(string.IsNullOrEmpty(Plan.BillingCycle) ? "" : " · " + Plan.BillingCycle)}{(HasPromo ? " · " + PromoNote : "")}";

    // 缓存为静态 Brush，避免每次绑定求值都 new SolidColorBrush + Color.Parse（GC 压力）
    private static readonly IBrush TierBrushPayg = new SolidColorBrush(Color.Parse("#10B981"));
    private static readonly IBrush TierBrushLite = new SolidColorBrush(Color.Parse("#6B7280"));
    private static readonly IBrush TierBrushPro = new SolidColorBrush(Color.Parse("#0EA5E9"));
    private static readonly IBrush TierBrushMax = new SolidColorBrush(Color.Parse("#1428A0"));
    // MiniMax 档次配色：Plus 琥珀 / Ultra 紫；Kimi Moderato 青 / Allegretto 靛 / Allegro 玫红，与 GLM 档次视觉区分（Max 落入默认深蓝）
    private static readonly IBrush TierBrushPlus = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush TierBrushUltra = new SolidColorBrush(Color.Parse("#7C3AED"));
    private static readonly IBrush TierBrushModerato = new SolidColorBrush(Color.Parse("#14B8A6"));
    private static readonly IBrush TierBrushAllegretto = new SolidColorBrush(Color.Parse("#6366F1"));
    private static readonly IBrush TierBrushAllegro = new SolidColorBrush(Color.Parse("#E11D48"));
    // 阶跃 Step Plan 档次配色（青 / 紫 / 深青），与 MiniMax（琥珀 / 紫）、Kimi、GLM 档次的 Plus/Pro/Max 重名区分
    private static readonly IBrush TierBrushStepPlus = new SolidColorBrush(Color.Parse("#06B6D4"));
    private static readonly IBrush TierBrushStepPro = new SolidColorBrush(Color.Parse("#A855F7"));
    private static readonly IBrush TierBrushStepMax = new SolidColorBrush(Color.Parse("#0F766E"));
    // 按量付费(DeepSeek)统一绿色系，与 GLM 订阅制档次视觉区分
    public IBrush TierBrush => IsPayAsYouGo
        ? TierBrushPayg
        : Plan.Brand == "StepFun"
            ? Tier switch { "Plus" => TierBrushStepPlus, "Pro" => TierBrushStepPro, _ => TierBrushStepMax }
            : Tier switch { "Lite" => TierBrushLite, "Pro" => TierBrushPro, "Plus" => TierBrushPlus, "Ultra" => TierBrushUltra, "Moderato" => TierBrushModerato, "Allegretto" => TierBrushAllegretto, "Allegro" => TierBrushAllegro, _ => TierBrushMax };

    private string _priceDisplay = "";
    public string PriceDisplay { get => _priceDisplay; set => this.RaiseAndSetIfChanged(ref _priceDisplay, value); }

    private string _perMillionDisplay = "";
    public string PerMillionDisplay { get => _perMillionDisplay; set => this.RaiseAndSetIfChanged(ref _perMillionDisplay, value); }

    private decimal _perMillionValue;
    public decimal PerMillionValue { get => _perMillionValue; set => this.RaiseAndSetIfChanged(ref _perMillionValue, value); }

    // 按量付费：折算到显示币种后的三档单价文本
    private string _cacheHitDisplay = "";
    public string CacheHitDisplay { get => _cacheHitDisplay; set => this.RaiseAndSetIfChanged(ref _cacheHitDisplay, value); }
    private string _cacheMissDisplay = "";
    public string CacheMissDisplay { get => _cacheMissDisplay; set => this.RaiseAndSetIfChanged(ref _cacheMissDisplay, value); }
    private string _outputPriceDisplay = "";
    public string OutputPriceDisplay { get => _outputPriceDisplay; set => this.RaiseAndSetIfChanged(ref _outputPriceDisplay, value); }

    // GLM 订阅制：高峰消耗倍率按使用时段加权后的系数文本（空 = 无高峰影响）
    private string _peakWeightText = "";
    public string PeakWeightText
    {
        get => _peakWeightText;
        set { this.RaiseAndSetIfChanged(ref _peakWeightText, value); this.RaisePropertyChanged(nameof(HasPeakWeight)); }
    }

    public bool HasPeakWeight => !string.IsNullOrEmpty(_peakWeightText);

    private int _rank;
    public int Rank
    {
        get => _rank;
        set { this.RaiseAndSetIfChanged(ref _rank, value); this.RaisePropertyChanged(nameof(RankText)); }
    }

    public string RankText => $"#{Rank}";

    private bool _isBestValue;
    public bool IsBestValue
    {
        get => _isBestValue;
        set { this.RaiseAndSetIfChanged(ref _isBestValue, value); this.RaisePropertyChanged(nameof(ValueLabel)); }
    }

    private double _valueScore;
    public double ValueScore
    {
        get => _valueScore;
        set { this.RaiseAndSetIfChanged(ref _valueScore, value); this.RaisePropertyChanged(nameof(ValueLabel)); }
    }

    public string ValueLabel => IsBestValue ? "最优性价比" : $"性价比 {ValueScore * 100:0}%";

    public PlanView(AiPlan plan) => Plan = plan;

    public static string CurrencySymbol(string c) => c switch { "CNY" => "¥", "USD" => "$", _ => "" };
}
