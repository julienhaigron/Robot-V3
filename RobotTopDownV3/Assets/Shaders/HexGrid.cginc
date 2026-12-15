#ifndef HEX_GRID_INCLUDED
#define HEX_GRID_INCLUDED

static const float2 s_hexNeighbors[6] =
{
    float2(1, 0), float2(0, 1), float2(-1, 1), float2(-1, 0), float2(0, -1), float2(1, -1)
};

static const float2 s_hexNormals[6] =
{
    float2(1, 0), float2(0.5, 0.8660254), float2(-0.5, 0.8660254), float2(-1, 0), float2(-0.5, -0.8660254), float2(0.5, -0.8660254)
};

static const float2 s_hexTangents[6] =
{
    float2(0, 1), float2(0.8660254, -0.5), float2(0.8660254, 0.5), float2(0, 1), float2(0.8660254, -0.5), float2(0.8660254, 0.5)
};

float2 HexRoundAxial (float2 _axial)
{
    float3 cube = float3(_axial.x, -_axial.x - _axial.y, _axial.y);
    float3 rounded = round(cube);
    float3 delta = abs(rounded - cube);

    if (delta.x > delta.y && delta.x > delta.z)
        rounded.x = -rounded.y - rounded.z;
    else if (delta.y > delta.z)
        rounded.y = -rounded.x - rounded.z;
    else
        rounded.z = -rounded.x - rounded.y;

    return rounded.xz;
}

float2 HexAxialOf (float2 _grid, float _innerRadius, float _outerRadius, out float2 _local)
{
    float row = _grid.y / (1.5 * _outerRadius);
    float2 axial = HexRoundAxial(float2(_grid.x / (2.0 * _innerRadius) - row * 0.5, row));
    _local = _grid - float2((axial.x + axial.y * 0.5) * 2.0 * _innerRadius, axial.y * 1.5 * _outerRadius);
    return axial;
}

float2 HexCellOf (float2 _axial)
{
    return float2(_axial.x + floor(_axial.y * 0.5), _axial.y);
}

float HexHash (float2 _cell)
{
    return frac(sin(dot(_cell, float2(12.9898, 78.233))) * 43758.5453);
}

#endif
