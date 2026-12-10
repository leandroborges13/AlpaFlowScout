namespace Scout.Infrastructure.Provedor;

/// <summary>
/// O que o plano grátis da API-Football responde (100 consultas por dia): só as temporadas 2022 a 2024.
/// Fora disso ele devolve "Free plans do not have access to this season" e a consulta conta na cota do mesmo jeito.
/// </summary>
public static class PlanoGratis
{
    public const int PrimeiraTemporada = 2022, UltimaTemporada = 2024;

    public static bool Cobre(int temporada) => temporada is >= PrimeiraTemporada and <= UltimaTemporada;
}
