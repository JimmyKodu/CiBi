using System;
using System.Collections.Generic;

namespace CiBi.Models;

public enum PlanType { Subscription, PayAsYouGo }

public sealed class AiPlan
{
    public required string Id { get; init; }
    public required string ShortName { get; init; }   // e.g. "Max 国际 V3"
    public required string FullName { get; init; }    // e.g. "GLM Coding Plan Max 国内版 V3"
    public required string Brand { get; init; }       // GLM / DeepSeek / Qwen / Kimi / MiniMax
    public required string Tier { get; init; }        // Lite / Pro / Max / Flash
    public required string Version { get; init; }     // V3 / V4 / V4.1 / 5.3 …
    public required string Region { get; init; }      // 国际版 / 国内版 / 按量付费
    public required PlanType Type { get; init; }      // 订阅制 / 按量付费
    public required string Currency { get; init; }    // USD / CNY
    public string BillingCycle { get; init; } = "";   // 年付 / 季付 / 月付（国内版 V3）

    // 订阅制字段
    public decimal PriceMonthly { get; init; }
    public decimal WeeklyTokensMillions { get; init; }
    public int TokenMultiplier { get; init; }          // ×1 / ×4 / ×5 / ×6 / ×14 / ×15 / ×16

    // 订阅制但官方直接给定月配额（M）的套餐（如 MiniMax），>0 时优先于周配额折算
    public decimal MonthlyQuotaMillions { get; init; }

    // 订阅制额度以 Credit 计（1M Credit = ¥1，如阶跃 Step Plan）；>0 时按 Credit 折算有效 token 单价
    public decimal MonthlyCreditMillions { get; init; }

    // 套餐内每 1M token 实付 = 锚定按量套餐综合单价 × 本系数；Credit 池取（月费 ÷ 月度 Credit 折算金额）
    public decimal CreditPoolFactor => MonthlyCreditMillions > 0 ? PriceMonthly / MonthlyCreditMillions : PaygAnchorFraction;

    // 订阅制无官方配额时（如 ChatGPT Plus）：每 1M 价格 = 锚定按量付费套餐综合单价 × 比例（0.05 = 1/20），随用量构成滑块联动；空 = 正常按配额折算
    public string PaygAnchorId { get; init; } = "";
    public decimal PaygAnchorFraction { get; init; } = 1m;

    // 按量付费字段：每 1M token 单价（套餐币种，空闲时段）
    public decimal CacheHitPrice { get; init; }        // 缓存命中
    public decimal CacheMissPrice { get; init; }       // 缓存未命中
    public decimal OutputPrice { get; init; }          // 输出

    // 高峰时段单价（每 1M token；与空闲同价表示不分时段）
    public decimal CacheHitPricePeak { get; init; }
    public decimal CacheMissPricePeak { get; init; }
    public decimal OutputPricePeak { get; init; }

    // 分时段扣减倍率：GLM Coding Plan V3（工作日 14-18）与 Step Plan 的 step-5（工作日 9-12、14-18）消耗 ×2；1 = 不分时段
    public int PeakMultiplier => (Brand == "GLM" && Type == PlanType.Subscription && Version == "V3")
        || (Brand == "StepFun" && Type == PlanType.Subscription) ? 2 : 1;

    // 订阅制按模型计的额度消耗速率（当前各套餐均 1x，额度按模型分列直接给定；<1 表示每 token 少计入配额，高峰同乘 PeakMultiplier）
    public decimal QuotaBurnRate { get; init; } = 1m;

    // 限时优惠：官方按折扣结算（消耗按原抵扣系数的 50% 计入 → 可用额度为常态的 2 倍），仅在起止日期内生效；
    // 起止按北京时间、含首尾，过期自动回落常态额度，页面无需改数据即可显示正确价格
    public decimal QuotaPromoFactor { get; init; } = 1m;   // 可用额度倍率（1 = 无优惠）
    public DateOnly? QuotaPromoStart { get; init; }
    public DateOnly? QuotaPromoEnd { get; init; }

    // 上下文窗口（tokens；0 = 未公布）
    public long ContextWindowTokens { get; init; }

    // 北京时间当天（官网优惠期按北京时间起止）
    public static DateOnly BeijingToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));

    public bool IsPromoActive(DateOnly today) =>
        QuotaPromoFactor != 1m
        && (QuotaPromoStart is null || today >= QuotaPromoStart.Value)
        && (QuotaPromoEnd is null || today <= QuotaPromoEnd.Value);

    // 生效中的周配额（已含优惠加成；优惠过期即回落常态）
    public decimal EffectiveWeeklyTokensMillions => EffectiveWeeklyTokensMillionsOn(BeijingToday());

    // 指定日期下的有效周配额（便于边界验证）
    public decimal EffectiveWeeklyTokensMillionsOn(DateOnly today) =>
        WeeklyTokensMillions * (IsPromoActive(today) ? QuotaPromoFactor : 1m);

    // 52 weeks / 12 months；直接给定月配额的套餐（MonthlyQuotaMillions > 0）不折算
    public decimal MonthlyTokensMillions => Type == PlanType.Subscription
        ? (MonthlyQuotaMillions > 0 ? MonthlyQuotaMillions : EffectiveWeeklyTokensMillions * (52m / 12m))
        : 0m;

    public static readonly IReadOnlyList<AiPlan> All =
    [
        // V3 国内版 — GLM-5.4 约 1.45 亿 / 周；GLM-5.3-Flash 常态 2.92 亿 / 周，限时优惠期（11/24–12/24）按折扣结算使额度翻倍至 5.84 亿 / 周（过期自动回落）；年付=七折 季付=八折 月付=原价；高峰（工作日 14-18）消耗 ×2 计入配额
        new() { Id = "v3-lite-cn-year", ShortName = "Lite 国内 V3 年付 · 5.4", FullName = "GLM Coding Plan Lite 国内版 V3 年付 · GLM-5.4",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 82.6m, Currency = "CNY", WeeklyTokensMillions = 145m, TokenMultiplier = 1 },
        new() { Id = "v3-lite-cn-year-flash", ShortName = "Lite 国内 V3 年付 · Flash", FullName = "GLM Coding Plan Lite 国内版 V3 年付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 82.6m, Currency = "CNY", WeeklyTokensMillions = 292m, TokenMultiplier = 1,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-pro-cn-year", ShortName = "Pro 国内 V3 年付 · 5.4", FullName = "GLM Coding Plan Pro 国内版 V3 年付 · GLM-5.4",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 376.6m, Currency = "CNY", WeeklyTokensMillions = 145m * 6, TokenMultiplier = 6 },
        new() { Id = "v3-pro-cn-year-flash", ShortName = "Pro 国内 V3 年付 · Flash", FullName = "GLM Coding Plan Pro 国内版 V3 年付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 376.6m, Currency = "CNY", WeeklyTokensMillions = 292m * 6, TokenMultiplier = 6,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-max-cn-year", ShortName = "Max 国内 V3 年付 · 5.4", FullName = "GLM Coding Plan Max 国内版 V3 年付 · GLM-5.4",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 754.6m, Currency = "CNY", WeeklyTokensMillions = 145m * 14, TokenMultiplier = 14 },
        new() { Id = "v3-max-cn-year-flash", ShortName = "Max 国内 V3 年付 · Flash", FullName = "GLM Coding Plan Max 国内版 V3 年付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 754.6m, Currency = "CNY", WeeklyTokensMillions = 292m * 14, TokenMultiplier = 14,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-lite-cn-quarter", ShortName = "Lite 国内 V3 季付 · 5.4", FullName = "GLM Coding Plan Lite 国内版 V3 季付 · GLM-5.4",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 94.4m, Currency = "CNY", WeeklyTokensMillions = 145m, TokenMultiplier = 1 },
        new() { Id = "v3-lite-cn-quarter-flash", ShortName = "Lite 国内 V3 季付 · Flash", FullName = "GLM Coding Plan Lite 国内版 V3 季付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 94.4m, Currency = "CNY", WeeklyTokensMillions = 292m, TokenMultiplier = 1,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-pro-cn-quarter", ShortName = "Pro 国内 V3 季付 · 5.4", FullName = "GLM Coding Plan Pro 国内版 V3 季付 · GLM-5.4",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 430.4m, Currency = "CNY", WeeklyTokensMillions = 145m * 6, TokenMultiplier = 6 },
        new() { Id = "v3-pro-cn-quarter-flash", ShortName = "Pro 国内 V3 季付 · Flash", FullName = "GLM Coding Plan Pro 国内版 V3 季付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 430.4m, Currency = "CNY", WeeklyTokensMillions = 292m * 6, TokenMultiplier = 6,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-max-cn-quarter", ShortName = "Max 国内 V3 季付 · 5.4", FullName = "GLM Coding Plan Max 国内版 V3 季付 · GLM-5.4",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 862.4m, Currency = "CNY", WeeklyTokensMillions = 145m * 14, TokenMultiplier = 14 },
        new() { Id = "v3-max-cn-quarter-flash", ShortName = "Max 国内 V3 季付 · Flash", FullName = "GLM Coding Plan Max 国内版 V3 季付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 862.4m, Currency = "CNY", WeeklyTokensMillions = 292m * 14, TokenMultiplier = 14,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-lite-cn-month", ShortName = "Lite 国内 V3 月付 · 5.4", FullName = "GLM Coding Plan Lite 国内版 V3 月付 · GLM-5.4",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 118m, Currency = "CNY", WeeklyTokensMillions = 145m, TokenMultiplier = 1 },
        new() { Id = "v3-lite-cn-month-flash", ShortName = "Lite 国内 V3 月付 · Flash", FullName = "GLM Coding Plan Lite 国内版 V3 月付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Lite", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 118m, Currency = "CNY", WeeklyTokensMillions = 292m, TokenMultiplier = 1,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-pro-cn-month", ShortName = "Pro 国内 V3 月付 · 5.4", FullName = "GLM Coding Plan Pro 国内版 V3 月付 · GLM-5.4",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 538m, Currency = "CNY", WeeklyTokensMillions = 145m * 6, TokenMultiplier = 6 },
        new() { Id = "v3-pro-cn-month-flash", ShortName = "Pro 国内 V3 月付 · Flash", FullName = "GLM Coding Plan Pro 国内版 V3 月付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Pro", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 538m, Currency = "CNY", WeeklyTokensMillions = 292m * 6, TokenMultiplier = 6,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },
        new() { Id = "v3-max-cn-month", ShortName = "Max 国内 V3 月付 · 5.4", FullName = "GLM Coding Plan Max 国内版 V3 月付 · GLM-5.4",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 1078m, Currency = "CNY", WeeklyTokensMillions = 145m * 14, TokenMultiplier = 14 },
        new() { Id = "v3-max-cn-month-flash", ShortName = "Max 国内 V3 月付 · Flash", FullName = "GLM Coding Plan Max 国内版 V3 月付 · GLM-5.3-Flash",
                Brand = "GLM", Tier = "Max", Version = "V3", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 1078m, Currency = "CNY", WeeklyTokensMillions = 292m * 14, TokenMultiplier = 14,
                QuotaPromoFactor = 2m, QuotaPromoStart = new DateOnly(2026, 11, 24), QuotaPromoEnd = new DateOnly(2026, 12, 24) },

        // DeepSeek 按量付费（国内，CNY，每 1M token 单价；高峰=北京时间工作日 9:00-12:00、14:00-18:00，周末不涨价，单价=空闲×2；上下文均 1M）
        new() { Id = "dsv41-flash", ShortName = "DeepSeek V4.1 Flash", FullName = "DeepSeek-V4.1-Flash 按量付费",
                Brand = "DeepSeek", Tier = "Flash", Version = "V4.1", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.02m, CacheHitPricePeak = 0.04m,
                CacheMissPrice = 1m, CacheMissPricePeak = 2m,
                OutputPrice = 4m, OutputPricePeak = 8m, ContextWindowTokens = 1_048_576 },
        new() { Id = "dsv4-pro", ShortName = "DeepSeek V4 Pro", FullName = "DeepSeek-V4-Pro-0813 按量付费",
                Brand = "DeepSeek", Tier = "Pro", Version = "V4", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.15m, CacheHitPricePeak = 0.30m,
                CacheMissPrice = 4.5m, CacheMissPricePeak = 9.0m,
                OutputPrice = 13.5m, OutputPricePeak = 27.0m, ContextWindowTokens = 1_048_576 },

        // 以下按量付费模型不分时段：高峰单价与空闲同价
        new() { Id = "glm-5.3-payg", ShortName = "GLM-5.3", FullName = "GLM-5.3 按量付费",
                Brand = "GLM", Tier = "GLM", Version = "5.3", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 2m, CacheHitPricePeak = 2m,
                CacheMissPrice = 8m, CacheMissPricePeak = 8m,
                OutputPrice = 28m, OutputPricePeak = 28m },
        new() { Id = "glm-5.3-flash-payg", ShortName = "GLM-5.3-Flash", FullName = "GLM-5.3-Flash 按量付费",
                Brand = "GLM", Tier = "GLM", Version = "5.3", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.23m, CacheHitPricePeak = 0.23m,
                CacheMissPrice = 0.8m, CacheMissPricePeak = 0.8m,
                OutputPrice = 2.8m, OutputPricePeak = 2.8m },
        // Qwen4-Max 按量付费 — 模型升级（输入 ¥10 / 输出 ¥30 / 缓存命中 ¥0.5，每 1M token），不分时段；取代原 Qwen3.8-Max
        new() { Id = "qwen4-max-payg", ShortName = "Qwen4-Max", FullName = "Qwen4-Max 按量付费",
                Brand = "Qwen", Tier = "Qwen", Version = "4", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.5m, CacheHitPricePeak = 0.5m,
                CacheMissPrice = 10m, CacheMissPricePeak = 10m,
                OutputPrice = 30m, OutputPricePeak = 30m },
        // Kimi K3.1 Pro 按量付费（输入 ¥13 / 输出 ¥68 / 缓存命中 ¥1.3，每 1M token；缓存写入价与输入同价，无需另建字段），不分时段
        // 高速版 K3.1 Pro Highspeed 价格与标准版一致，按约定不收录
        new() { Id = "kimi-k31-pro-payg", ShortName = "Kimi K3.1 Pro", FullName = "Kimi K3.1 Pro 按量付费",
                Brand = "Kimi", Tier = "Kimi", Version = "K3.1", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 1.3m, CacheHitPricePeak = 1.3m,
                CacheMissPrice = 13m, CacheMissPricePeak = 13m,
                OutputPrice = 68m, OutputPricePeak = 68m },
        new() { Id = "kimi-k3-payg", ShortName = "Kimi K3", FullName = "Kimi K3 按量付费",
                Brand = "Kimi", Tier = "Kimi", Version = "K3", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 2m, CacheHitPricePeak = 2m,
                CacheMissPrice = 20m, CacheMissPricePeak = 20m,
                OutputPrice = 100m, OutputPricePeak = 100m, ContextWindowTokens = 1_048_576 },
        // MiniMax-M3.1-Flash 按量付费 — 模型升级后的新单价（缓存命中 0.10 / 缓存未命中 1 / 输出 4，每 1M token，元），不分时段；取代原 MiniMax-M3 上下文档
        // 按量付费不单独设档次筛选（同 GLM），随品牌复选框一并显示；Tier 仅用于卡片标题展示
        new() { Id = "mm-m31-flash-payg", ShortName = "MiniMax-M3.1-Flash", FullName = "MiniMax-M3.1-Flash 按量付费",
                Brand = "MiniMax", Tier = "M3.1-Flash", Version = "M3.1", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.10m, CacheHitPricePeak = 0.10m,
                CacheMissPrice = 1m, CacheMissPricePeak = 1m,
                OutputPrice = 4m, OutputPricePeak = 4m, ContextWindowTokens = 1_048_576 },
        // MiniMax-M4 按量付费 — 2026-12-03 发布的旗舰模型（缓存读取 0.30 / 缓存未命中 5 / 输出 20，每 1M token，元），不分时段；与 M3.1-Flash 并列
        new() { Id = "mm-m4-payg", ShortName = "MiniMax-M4", FullName = "MiniMax-M4 按量付费",
                Brand = "MiniMax", Tier = "M4", Version = "M4", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.30m, CacheHitPricePeak = 0.30m,
                CacheMissPrice = 5m, CacheMissPricePeak = 5m,
                OutputPrice = 20m, OutputPricePeak = 20m, ContextWindowTokens = 1_048_576 },
        // GPT-6.2 Astra 按量付费（USD，不分时段）— 普通输入 $8 / 缓存读取（命中）$0.4 / 输出（含推理 token）$40（每 1M token）；取代原 GPT-6 Astra 上下文档分档
        // 按量付费不单独设档次筛选（同 GLM / MiniMax），随品牌复选框一并显示；Tier 仅用于卡片标题展示
        new() { Id = "gpt6-2-astra-payg", ShortName = "GPT-6.2 Astra", FullName = "GPT-6.2 Astra 按量付费",
                Brand = "OpenAI", Tier = "Astra", Version = "6.2", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "USD",
                CacheHitPrice = 0.40m, CacheHitPricePeak = 0.40m,
                CacheMissPrice = 8m, CacheMissPricePeak = 8m,
                OutputPrice = 40m, OutputPricePeak = 40m },
        // Step 5 按量付费（国内，CNY，每 1M token 单价）— Model ID `step-5`：输入（缓存未命中）7 / 输入（缓存命中）0.70 / 输出 20，不分时段
        // 上下文 1M tokens、最大输出 64K；Step Plan 订阅套餐另按 Credit 折算（见下方订阅制条目）
        new() { Id = "step-5-payg", ShortName = "Step 5", FullName = "Step 5 按量付费",
                Brand = "StepFun", Tier = "Step 5", Version = "5", Region = "按量付费", Type = PlanType.PayAsYouGo, Currency = "CNY",
                CacheHitPrice = 0.70m, CacheHitPricePeak = 0.70m,
                CacheMissPrice = 7m, CacheMissPricePeak = 7m,
                OutputPrice = 20m, OutputPricePeak = 20m, ContextWindowTokens = 1_048_576 },

        // ChatGPT Plus — 月付 $20；无官方配额，按 GPT-6.2 Astra API 综合单价 1/20 暴力折算（无国内版，不参与地区/周期筛选）
        new() { Id = "chatgpt-plus", ShortName = "ChatGPT Plus", FullName = "ChatGPT Plus 订阅",
                Brand = "OpenAI", Tier = "Plus", Version = "—", Region = "国际版", Type = PlanType.Subscription,
                PriceMonthly = 20m, Currency = "USD", PaygAnchorId = "gpt6-2-astra-payg", PaygAnchorFraction = 0.05m },

        // MiniMax Token Plan / M Plan — 国内 CNY，月付；额度按模型分双轨（类似 GLM 的 5.4 / Flash 分列）：
        // M3.1-Flash 轨：官方标称月配额 Plus 6亿 / Max 18亿 / Ultra 71亿，实测约 3 倍（18亿 / 54亿 / 213亿），额度不变；
        // M4 轨：按官方 M Plan 相对用量（Go 1× / Explore 3× / Build 12×）折算，基数 Go(Plus) 每月 1.4 亿 → 4.2 亿 / 16.8 亿
        new() { Id = "mm-plus", ShortName = "MiniMax Plus · Flash", FullName = "MiniMax Token Plan Plus · M3.1-Flash",
                Brand = "MiniMax", Tier = "Plus", Version = "M3.1-Flash", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 49m, Currency = "CNY", MonthlyQuotaMillions = 1800m },
        new() { Id = "mm-plus-m4", ShortName = "MiniMax Plus · M4", FullName = "MiniMax Token Plan Plus · M4",
                Brand = "MiniMax", Tier = "Plus", Version = "M4", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 49m, Currency = "CNY", MonthlyQuotaMillions = 140m },
        new() { Id = "mm-max", ShortName = "MiniMax Max · Flash", FullName = "MiniMax Token Plan Max · M3.1-Flash",
                Brand = "MiniMax", Tier = "Max", Version = "M3.1-Flash", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 119m, Currency = "CNY", MonthlyQuotaMillions = 5400m },
        new() { Id = "mm-max-m4", ShortName = "MiniMax Max · M4", FullName = "MiniMax Token Plan Max · M4",
                Brand = "MiniMax", Tier = "Max", Version = "M4", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 119m, Currency = "CNY", MonthlyQuotaMillions = 420m },
        new() { Id = "mm-ultra", ShortName = "MiniMax Ultra · Flash", FullName = "MiniMax Token Plan Ultra · M3.1-Flash",
                Brand = "MiniMax", Tier = "Ultra", Version = "M3.1-Flash", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 469m, Currency = "CNY", MonthlyQuotaMillions = 21300m },
        new() { Id = "mm-ultra-m4", ShortName = "MiniMax Ultra · M4", FullName = "MiniMax Token Plan Ultra · M4",
                Brand = "MiniMax", Tier = "Ultra", Version = "M4", Region = "国内版", Type = PlanType.Subscription,
                PriceMonthly = 469m, Currency = "CNY", MonthlyQuotaMillions = 1680m },

        // Step Plan 订阅（阶跃星辰）— 国内 CNY；Credit 月池，1M Credit = ¥1，额度按月发放、月末清零、不结转
        // 月度额度：Plus 1,600M / Pro 8,000M / Max 20,000M Credit；月费 ¥99 / ¥199 / ¥399（季付、年付更便宜，此处按折算月费计入）
        // Credit 扣减与按量价同源（1M Credit = ¥1），故套餐内每 1M token 实付 = Step 5 按量综合单价 × (月费 ÷ 月度 Credit 金额)
        // step-5 高峰时段（北京时间周一至周五 09:00-12:00、14:00-18:00）Credit 消耗 ×2 → 同额度可买 token 减半
        new() { Id = "step-plus-m", ShortName = "Step Plan Plus", FullName = "Step Plan Plus 月付",
                Brand = "StepFun", Tier = "Plus", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 99m, Currency = "CNY", MonthlyCreditMillions = 1600m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-plus-q", ShortName = "Step Plan Plus 季付", FullName = "Step Plan Plus 季付",
                Brand = "StepFun", Tier = "Plus", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 269m / 3m, Currency = "CNY", MonthlyCreditMillions = 1600m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-plus-y", ShortName = "Step Plan Plus 年付", FullName = "Step Plan Plus 年付",
                Brand = "StepFun", Tier = "Plus", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 936m / 12m, Currency = "CNY", MonthlyCreditMillions = 1600m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-pro-m", ShortName = "Step Plan Pro", FullName = "Step Plan Pro 月付",
                Brand = "StepFun", Tier = "Pro", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 199m, Currency = "CNY", MonthlyCreditMillions = 8000m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-pro-q", ShortName = "Step Plan Pro 季付", FullName = "Step Plan Pro 季付",
                Brand = "StepFun", Tier = "Pro", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 539m / 3m, Currency = "CNY", MonthlyCreditMillions = 8000m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-pro-y", ShortName = "Step Plan Pro 年付", FullName = "Step Plan Pro 年付",
                Brand = "StepFun", Tier = "Pro", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 1860m / 12m, Currency = "CNY", MonthlyCreditMillions = 8000m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-max-m", ShortName = "Step Plan Max", FullName = "Step Plan Max 月付",
                Brand = "StepFun", Tier = "Max", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 399m, Currency = "CNY", MonthlyCreditMillions = 20000m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-max-q", ShortName = "Step Plan Max 季付", FullName = "Step Plan Max 季付",
                Brand = "StepFun", Tier = "Max", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "季付",
                PriceMonthly = 1129m / 3m, Currency = "CNY", MonthlyCreditMillions = 20000m, PaygAnchorId = "step-5-payg" },
        new() { Id = "step-max-y", ShortName = "Step Plan Max 年付", FullName = "Step Plan Max 年付",
                Brand = "StepFun", Tier = "Max", Version = "Step 5", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 4266m / 12m, Currency = "CNY", MonthlyCreditMillions = 20000m, PaygAnchorId = "step-5-payg" },

        // Kimi For Coding 月付订阅 — 国内 CNY，每周额度官方给定（Moderato 48M/周；Allegretto / Allegro 为其 5 / 15 倍）
        new() { Id = "kimi-moderato-cn", ShortName = "Moderato 国内", FullName = "Kimi For Coding Moderato 国内版 月付",
                Brand = "Kimi", Tier = "Moderato", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 99m, Currency = "CNY", WeeklyTokensMillions = 48m, TokenMultiplier = 1 },
        new() { Id = "kimi-allegretto-cn", ShortName = "Allegretto 国内", FullName = "Kimi For Coding Allegretto 国内版 月付",
                Brand = "Kimi", Tier = "Allegretto", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 199m, Currency = "CNY", WeeklyTokensMillions = 48m * 5, TokenMultiplier = 5 },
        new() { Id = "kimi-allegro-cn", ShortName = "Allegro 国内", FullName = "Kimi For Coding Allegro 国内版 月付",
                Brand = "Kimi", Tier = "Allegro", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "月付",
                PriceMonthly = 699m, Currency = "CNY", WeeklyTokensMillions = 48m * 15, TokenMultiplier = 15 },

        // Kimi 年付 — 价格已折算为月费（国内 948/1908/6708 元每年 ÷ 12 = 79/159/559，约八折）
        new() { Id = "kimi-moderato-cn-year", ShortName = "Moderato 国内 年付", FullName = "Kimi For Coding Moderato 国内版 年付",
                Brand = "Kimi", Tier = "Moderato", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 79m, Currency = "CNY", WeeklyTokensMillions = 48m, TokenMultiplier = 1 },
        new() { Id = "kimi-allegretto-cn-year", ShortName = "Allegretto 国内 年付", FullName = "Kimi For Coding Allegretto 国内版 年付",
                Brand = "Kimi", Tier = "Allegretto", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 159m, Currency = "CNY", WeeklyTokensMillions = 48m * 5, TokenMultiplier = 5 },
        new() { Id = "kimi-allegro-cn-year", ShortName = "Allegro 国内 年付", FullName = "Kimi For Coding Allegro 国内版 年付",
                Brand = "Kimi", Tier = "Allegro", Version = "—", Region = "国内版", Type = PlanType.Subscription, BillingCycle = "年付",
                PriceMonthly = 559m, Currency = "CNY", WeeklyTokensMillions = 48m * 15, TokenMultiplier = 15 },
    ];
}
