// Deflater.cs
//
// Copyright (C) 2001 Mike Krueger
// Copyright (C) 2004 John Reilly
//
// This file was translated from java, it was part of the GNU Classpath
// Copyright (C) 2001 Free Software Foundation, Inc.
//
// This program is free software; you can redistribute it and/or
// modify it under the terms of the GNU General Public License
// as published by the Free Software Foundation; either version 2
// of the License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place - Suite 330, Boston, MA  02111-1307, USA.
//
// Linking this library statically or dynamically with other modules is
// making a combined work based on this library.  Thus, the terms and
// conditions of the GNU General Public License cover the whole
// combination.
// 
// As a special exception, the copyright holders of this library give you
// permission to link this library with independent modules to produce an
// executable, regardless of the license terms of these independent
// modules, and to copy and distribute the resulting executable under
// terms of your choice, provided that you also meet, for each linked
// independent module, the terms and conditions of the license of that
// module.  An independent module is a module which is not derived from
// or based on this library.  If you modify this library, you may extend
// this exception to your version of the library, but you are not
// obligated to do so.  If you do not wish to do so, delete this
// exception statement from your version.

using System;
using System.IO;
using System.IO.Compression;

using ICSharpCode.SharpZipLib.Checksums;

namespace ICSharpCode.SharpZipLib.Zip.Compression
{
	/// <summary>
	/// Strategies for deflater. Stored for API compatibility. The BCL deflate
	/// stream does not expose a strategy switch.
	/// </summary>
	public enum DeflateStrategy
	{
		/// <summary>
		/// The default strategy
		/// </summary>
		Default = 0,

		/// <summary>
		/// This strategy will only allow longer string repetitions.  It is
		/// useful for random data with a small character set.
		/// </summary>
		Filtered = 1,

		/// <summary>
		/// This strategy will not look for string repetitions at all.  It
		/// only encodes with Huffman trees (which means, that more common
		/// characters get a smaller encoding.
		/// </summary>
		HuffmanOnly = 2
	}

	/// <summary>
	/// Compresses with the deflate algorithm (RFC 1951) via
	/// <see cref="DeflateStream"/>. When <c>noZlibHeaderOrFooter</c> is false,
	/// a zlib (RFC 1950) header and Adler32 footer wrap that raw stream.
	/// </summary>
	public class Deflater
	{
		#region Public Constants
		/// <summary>
		/// The best and slowest compression level.  This tries to find very
		/// long and distant string repetitions.
		/// </summary>
		public const int BEST_COMPRESSION = 9;

		/// <summary>
		/// The worst but fastest compression level.
		/// </summary>
		public const int BEST_SPEED = 1;

		/// <summary>
		/// The default compression level.
		/// </summary>
		public const int DEFAULT_COMPRESSION = -1;

		/// <summary>
		/// This level won't compress at all but output uncompressed blocks.
		/// </summary>
		public const int NO_COMPRESSION = 0;

		/// <summary>
		/// The compression method.  This is the only method supported so far.
		/// There is no need to use this constant at all.
		/// </summary>
		public const int DEFLATED = 8;
		#endregion

		#region Constructors
		/// <summary>
		/// Creates a new deflater with default compression level.
		/// </summary>
		public Deflater()
			: this(DEFAULT_COMPRESSION, false)
		{
		}

		/// <summary>
		/// Creates a new deflater with given compression level.
		/// </summary>
		/// <param name="level">
		/// the compression level, a value between NO_COMPRESSION
		/// and BEST_COMPRESSION, or DEFAULT_COMPRESSION.
		/// </param>
		/// <exception cref="System.ArgumentOutOfRangeException">if lvl is out of range.</exception>
		public Deflater(int level)
			: this(level, false)
		{
		}

		/// <summary>
		/// Creates a new deflater with given compression level.
		/// </summary>
		/// <param name="level">
		/// the compression level, a value between NO_COMPRESSION
		/// and BEST_COMPRESSION.
		/// </param>
		/// <param name="noZlibHeaderOrFooter">
		/// true, if we should suppress the Zlib/RFC1950 header at the
		/// beginning and the adler checksum at the end of the output.  This is
		/// useful for the GZIP/PKZIP formats.
		/// </param>
		/// <exception cref="System.ArgumentOutOfRangeException">if lvl is out of range.</exception>
		public Deflater(int level, bool noZlibHeaderOrFooter)
		{
			this.noZlibHeaderOrFooter = noZlibHeaderOrFooter;
			SetLevel(level);
			pending = new PendingOutput();
			adler = new Adler32();
		}
		#endregion

		/// <summary>
		/// Resets the deflater.  The deflater acts afterwards as if it was
		/// just created with the same compression level and strategy as it
		/// had before.
		/// </summary>
		public void Reset()
		{
			CloseCompressor();
			pending.Clear();
			adler.Reset();
			totalIn = 0;
			totalOut = 0;
			finished = false;
			headerWritten = false;
		}

		/// <summary>
		/// Gets the current adler checksum of the data that was processed so far.
		/// </summary>
		public int Adler
		{
			get { return (int)adler.Value; }
		}

		/// <summary>
		/// Gets the number of input bytes processed so far.
		/// </summary>
		public long TotalIn
		{
			get { return totalIn; }
		}

		/// <summary>
		/// Gets the number of output bytes so far.
		/// </summary>
		public long TotalOut
		{
			get { return totalOut; }
		}

		/// <summary>
		/// Flushes the current input block. Further calls to Deflate()
		/// return compressed bytes already produced. The BCL stream emits a
		/// full flush only when <see cref="Finish"/> is called.
		/// </summary>
		public void Flush()
		{
			if (deflate != null) {
				deflate.Flush();
			}
		}

		/// <summary>
		/// Finishes the deflater with the current input block.  It is an error
		/// to give more input after this method was called.  This method must
		/// be called to force all bytes to be flushed.
		/// </summary>
		public void Finish()
		{
			if (finished) {
				return;
			}

			EnsureCompressor();
			CloseCompressor();

			// DeflateStream writes no bytes at all when nothing was compressed.
			// A raw deflate stream still needs an empty final block.
			if (totalIn == 0) {
				pending.WriteByte(0x03);
				pending.WriteByte(0x00);
			}

			if (!noZlibHeaderOrFooter) {
				int sum = (int)adler.Value;
				pending.WriteByte((byte)(sum >> 24));
				pending.WriteByte((byte)(sum >> 16));
				pending.WriteByte((byte)(sum >> 8));
				pending.WriteByte((byte)sum);
			}

			finished = true;
		}

		/// <summary>
		/// Returns true if the stream was finished and no more output bytes
		/// are available.
		/// </summary>
		public bool IsFinished
		{
			get { return finished && pending.Available == 0; }
		}

		/// <summary>
		/// Returns true, if the input buffer is empty.
		/// You should then call setInput().
		/// NOTE: This method can also return true when the stream
		/// was finished.
		/// </summary>
		public bool IsNeedingInput
		{
			get { return pending.Available == 0; }
		}

		/// <summary>
		/// Sets the data which should be compressed next.  This should be only
		/// called when needsInput indicates that more input is needed.
		/// If you call setInput when needsInput() returns false, the
		/// previous input that is still pending will be thrown away.
		/// The given byte array should not be changed, before needsInput() returns
		/// true again.
		/// This call is equivalent to <code>setInput(input, 0, input.length)</code>.
		/// </summary>
		/// <param name="input">
		/// the buffer containing the input data.
		/// </param>
		/// <exception cref="System.InvalidOperationException">
		/// if the buffer was finished() or ended().
		/// </exception>
		public void SetInput(byte[] input)
		{
			SetInput(input, 0, input.Length);
		}

		/// <summary>
		/// Sets the data which should be compressed next.  This should be
		/// only called when needsInput indicates that more input is needed.
		/// The given byte array should not be changed, before needsInput() returns
		/// true again.
		/// </summary>
		/// <param name="input">
		/// the buffer containing the input data.
		/// </param>
		/// <param name="offset">
		/// the start of the data.
		/// </param>
		/// <param name="count">
		/// the number of data bytes of input.
		/// </param>
		/// <exception cref="System.InvalidOperationException">
		/// if the buffer was Finish()ed or if previous input is still pending.
		/// </exception>
		public void SetInput(byte[] input, int offset, int count)
		{
			if (input == null) {
				throw new ArgumentNullException("input");
			}
			if (offset < 0 || count < 0 || offset + count > input.Length) {
				throw new ArgumentOutOfRangeException("count");
			}
			if (finished) {
				throw new InvalidOperationException("Finish() already called");
			}
			if (count == 0) {
				return;
			}

			EnsureCompressor();
			adler.Update(input, offset, count);
			totalIn += count;
			deflate.Write(input, offset, count);
		}

		/// <summary>
		/// Sets the compression level.  There is no guarantee of the exact
		/// position of the change, but if you call this when needsInput is
		/// true the change of compression level will occur somewhere near
		/// before the end of the so far given input.
		/// </summary>
		/// <param name="level">
		/// the new compression level.
		/// </param>
		public void SetLevel(int level)
		{
			if (level == DEFAULT_COMPRESSION) {
				level = 6;
			} else if (level < NO_COMPRESSION || level > BEST_COMPRESSION) {
				throw new ArgumentOutOfRangeException("level");
			}

			this.level = level;
		}

		/// <summary>
		/// Get current compression level
		/// </summary>
		/// <returns>Returns the current compression level.</returns>
		public int GetLevel()
		{
			return level;
		}

		/// <summary>
		/// Sets the compression strategy. DeflateStream has no strategy switch,
		/// so the value is checked and then ignored.
		/// </summary>
		/// <param name="strategy">
		/// The new compression strategy.
		/// </param>
		public void SetStrategy(DeflateStrategy strategy)
		{
			if (strategy != DeflateStrategy.Default
				&& strategy != DeflateStrategy.Filtered
				&& strategy != DeflateStrategy.HuffmanOnly) {
				throw new ArgumentOutOfRangeException("strategy");
			}
		}

		/// <summary>
		/// Deflates the current input block with to the given array.
		/// </summary>
		/// <param name="output">
		/// The buffer where compressed data is stored
		/// </param>
		/// <returns>
		/// The number of compressed bytes added to the output, or 0 if either
		/// IsNeedingInput() or IsFinished returns true or length is zero.
		/// </returns>
		public int Deflate(byte[] output)
		{
			return Deflate(output, 0, output.Length);
		}

		/// <summary>
		/// Deflates the current input block to the given array.
		/// </summary>
		/// <param name="output">
		/// Buffer to store the compressed data.
		/// </param>
		/// <param name="offset">
		/// Offset into the output array.
		/// </param>
		/// <param name="length">
		/// The maximum number of bytes that may be stored.
		/// </param>
		/// <returns>
		/// The number of compressed bytes added to the output, or 0 if either
		/// needsInput() or finished() returns true or length is zero.
		/// </returns>
		public int Deflate(byte[] output, int offset, int length)
		{
			if (output == null) {
				throw new ArgumentNullException("output");
			}
			if (offset < 0 || length < 0 || offset + length > output.Length) {
				throw new ArgumentOutOfRangeException("length");
			}

			int count = pending.Pull(output, offset, length);
			totalOut += count;
			return count;
		}

		/// <summary>
		/// Sets the dictionary which should be used in the deflate process.
		/// This call is equivalent to <code>setDictionary(dict, 0, dict.Length)</code>.
		/// </summary>
		/// <param name="dictionary">
		/// the dictionary.
		/// </param>
		public void SetDictionary(byte[] dictionary)
		{
			SetDictionary(dictionary, 0, dictionary.Length);
		}

		/// <summary>
		/// Sets the dictionary which should be used in the deflate process.
		/// Preset dictionaries are not available from DeflateStream.
		/// </summary>
		public void SetDictionary(byte[] dictionary, int index, int count)
		{
			throw new NotSupportedException("Preset dictionaries are not supported by DeflateStream.");
		}

		void EnsureCompressor()
		{
			if (deflate != null) {
				return;
			}

			if (!noZlibHeaderOrFooter && !headerWritten) {
				WriteZlibHeader();
				headerWritten = true;
			}

			deflate = new DeflateStream(pending, CompressionMode.Compress, true);
		}

		void WriteZlibHeader()
		{
			// CMF/FLG from RFC 1950. Checksum makes the 16-bit header divisible by 31.
			int header = (DEFLATED + ((15 - 8) << 4)) << 8;
			int levelFlags = (level - 1) >> 1;
			if (levelFlags < 0 || levelFlags > 3) {
				levelFlags = 3;
			}
			header |= levelFlags << 6;
			header += 31 - (header % 31);
			pending.WriteByte((byte)(header >> 8));
			pending.WriteByte((byte)header);
		}

		void CloseCompressor()
		{
			if (deflate == null) {
				return;
			}

			DeflateStream stream = deflate;
			deflate = null;
			stream.Close();
		}

		#region Instance Fields
		int level;
		bool noZlibHeaderOrFooter;
		bool finished;
		bool headerWritten;
		long totalIn;
		long totalOut;
		PendingOutput pending;
		DeflateStream deflate;
		Adler32 adler;
		#endregion

		/// <summary>
		/// Byte queue that DeflateStream writes compressed bytes into.
		/// </summary>
		sealed class PendingOutput : Stream
		{
			byte[] data = new byte[4096];
			int readPos;
			int writePos;

			public int Available
			{
				get { return writePos - readPos; }
			}

			public void Clear()
			{
				readPos = 0;
				writePos = 0;
			}

			public int Pull(byte[] output, int offset, int length)
			{
				int count = Available;
				if (count > length) {
					count = length;
				}
				if (count > 0) {
					Buffer.BlockCopy(data, readPos, output, offset, count);
					readPos += count;
					if (readPos == writePos) {
						readPos = 0;
						writePos = 0;
					}
				}
				return count;
			}

			public override void Write(byte[] buffer, int offset, int count)
			{
				if (count <= 0) {
					return;
				}
				Ensure(count);
				Buffer.BlockCopy(buffer, offset, data, writePos, count);
				writePos += count;
			}

			public override void WriteByte(byte value)
			{
				Ensure(1);
				data[writePos++] = value;
			}

			void Ensure(int count)
			{
				if (readPos > 0 && writePos + count > data.Length) {
					int pending = Available;
					Buffer.BlockCopy(data, readPos, data, 0, pending);
					readPos = 0;
					writePos = pending;
				}
				if (writePos + count > data.Length) {
					int size = data.Length;
					while (writePos + count > size) {
						size *= 2;
					}
					byte[] grown = new byte[size];
					Buffer.BlockCopy(data, readPos, grown, 0, Available);
					writePos = Available;
					readPos = 0;
					data = grown;
				}
			}

			public override bool CanRead { get { return false; } }
			public override bool CanSeek { get { return false; } }
			public override bool CanWrite { get { return true; } }
			public override long Length { get { return Available; } }
			public override long Position
			{
				get { return writePos; }
				set { throw new NotSupportedException(); }
			}
			public override void Flush() { }
			public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
			public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
			public override void SetLength(long value) { throw new NotSupportedException(); }
		}
	}
}
