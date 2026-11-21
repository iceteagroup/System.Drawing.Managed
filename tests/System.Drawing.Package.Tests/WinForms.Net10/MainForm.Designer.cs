// Copyright (c) Ice Tea Group LLC.

namespace PackageScenarios;

/// <content>Designer-style code: fully qualified System.Drawing names.</content>
public partial class MainForm
{
	private System.Windows.Forms.PictureBox pictureBox1 = null!;
	private System.Windows.Forms.Label label1 = null!;

	private void InitializeComponent()
	{
		System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
		this.pictureBox1 = new System.Windows.Forms.PictureBox();
		this.label1 = new System.Windows.Forms.Label();
		((System.ComponentModel.ISupportInitialize)this.pictureBox1).BeginInit();
		this.SuspendLayout();

		this.pictureBox1.Location = new System.Drawing.Point(12, 12);
		this.pictureBox1.Name = "pictureBox1";
		this.pictureBox1.Size = new System.Drawing.Size(100, 50);
		this.pictureBox1.BackColor = System.Drawing.SystemColors.Control;
		this.pictureBox1.Image = (System.Drawing.Image?)resources.GetObject("pictureBox1.Image");

		this.label1.AutoSize = true;
		this.label1.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
		this.label1.ForeColor = System.Drawing.Color.FromArgb(64, 64, 64);
		this.label1.Location = new System.Drawing.Point(12, 70);
		this.label1.Name = "label1";
		this.label1.Text = "SDM";

		this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
		this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
		this.ClientSize = new System.Drawing.Size(300, 200);
		this.Controls.Add(this.pictureBox1);
		this.Controls.Add(this.label1);
		this.Name = "MainForm";
		((System.ComponentModel.ISupportInitialize)this.pictureBox1).EndInit();
		this.ResumeLayout(false);
		this.PerformLayout();
	}
}
