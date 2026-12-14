using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;

namespace BezBez01;

public class BezBezGame : Game
{
    private GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;

    private const int _WindowWidth = 1700;
    private const int _WindowHeight = 950;
    protected Rectangle _gameBoundingBox;

    // Control points for the Bezier curve (quadratic)
    private Vector2 _p0 = new Vector2(850, 475);  // Start point
    private Vector2 _p1 = new Vector2(1800, -800);  // Control point 1
    private Vector2 _p2 = new Vector2(1800, 1800);  // Control point 2
    private Vector2 _p3 = new Vector2(850, 475); // End point

    private Vector2 _p4 = new Vector2(850, 475);  // Start point
    private Vector2 _p5 = new Vector2(100, -200);  // Control point 1
    private Vector2 _p6 = new Vector2(100, 1200);  // Control point 2
    private Vector2 _p7 = new Vector2(850, 475); // End point


    private List<Vector2> _trackPoints;
    private List<Vector2> _trackPoints2;

    // Track settings
    private const int TrackSegments = 100;  // Number of segments to render the track
    private const int TrackSegments2 = 100;
    public BezBezGame()
    {
        _gameBoundingBox = new Rectangle(0, 0, (int)(_WindowWidth), (int)(_WindowHeight));
        _graphics = new GraphicsDeviceManager(this);
        _graphics.PreferredBackBufferWidth = _WindowWidth;
        _graphics.PreferredBackBufferHeight = _WindowHeight;
        Content.RootDirectory = "Content";
    }

    protected override void Initialize()
    {
        base.Initialize();
        _graphics.ApplyChanges();
        _trackPoints = new List<Vector2>();
        _trackPoints2 = new List<Vector2>();
        GenerateTrack();
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        if (keyboardState.IsKeyDown(Keys.Escape))  // Exit game on Escape
        {
            Exit();
        }

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);

        _spriteBatch.Begin();

        // Draw the track
        for (int i = 1; i < _trackPoints.Count; i++)
        {
            DrawLine(_trackPoints[i - 1], _trackPoints[i], Color.White);
        }
        for (int i = 1; i < _trackPoints2.Count; i++)
        {
            DrawLine(_trackPoints2[i - 1], _trackPoints2[i], Color.White);
        }

        _spriteBatch.End();

        base.Draw(gameTime);
    }

    // Bezier curve calculation for quadratic Bezier curve
    private Vector2 CalculateRightBezier(float t, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        float oneMinusT = 1 - t;
        float tSquared = t * t;
        float oneMinusTSquared = oneMinusT * oneMinusT;
        float tCubed = t * tSquared;

        float x = oneMinusTSquared * oneMinusT * p0.X + 3 * oneMinusTSquared * t * p1.X + 3 * oneMinusT * tSquared * p2.X + tCubed * p3.X;
        float y = oneMinusTSquared * oneMinusT * p0.Y + 3 * oneMinusTSquared * t * p1.Y + 3 * oneMinusT * tSquared * p2.Y + tCubed * p3.Y;

        

        return new Vector2(x, y);
    }
    private Vector2 CalculateLeftBezier(float t, Vector2 p4, Vector2 p5, Vector2 p6, Vector2 p7)
    {
        float oneMinusT = 1 - t;
        float tSquared = t * t;
        float oneMinusTSquared = oneMinusT * oneMinusT;
        float tCubed = t * tSquared;

        float x = oneMinusTSquared * oneMinusT * p4.X + 3 * oneMinusTSquared * t * p5.X + 3 * oneMinusT * tSquared * p6.X + tCubed * p7.X;
        float y = oneMinusTSquared * oneMinusT * p4.Y + 3 * oneMinusTSquared * t * p5.Y + 3 * oneMinusT * tSquared * p6.Y + tCubed * p7.Y;

        

        return new Vector2(x, y);
    }

    // Generate the track points along the Bezier curve
    private void GenerateTrack()
    {
        for (float t = 0; t <= 1; t += 1f / TrackSegments)
        {
            _trackPoints.Add(CalculateRightBezier(t, _p0, _p1, _p2, _p3));
            
        }

        for (float t = 0; t <= 1; t += 1f / TrackSegments2)
        {
            _trackPoints2.Add(CalculateLeftBezier(t, _p4, _p5, _p6, _p7));
        }

        
    }



    // Simple line drawing method using SpriteBatch
    private void DrawLine(Vector2 start, Vector2 end, Color color)
    {
        var lineTexture = new Texture2D(GraphicsDevice, 1, 1);
        lineTexture.SetData(new[] { color });

        Vector2 direction = end - start;
        float length = direction.Length(); //width of track
        float angle = (float)Math.Atan2(direction.Y, direction.X);

        _spriteBatch.Draw(lineTexture, start, null, color, angle, Vector2.Zero, new Vector2(length, 150), SpriteEffects.None, 0);
    }
}


