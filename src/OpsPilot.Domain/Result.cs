namespace OpsPilot.Domain;

public readonly record struct Success;

public readonly union Result(Success, Error);

public readonly union Result<T>(T, Error);
